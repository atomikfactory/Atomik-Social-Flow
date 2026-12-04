using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Transfers a validated video to a device: computes a sanitized, unique remote file
/// name, delegates the push to <see cref="IVideoTransferService" />, and verifies the returned
/// size matches the source.</summary>
public sealed class TransferVideoUseCase(IVideoTransferService transferService)
{
    /// <summary>The fixed remote directory videos are pushed into.</summary>
    public const string RemoteDirectory = "/sdcard/Movies/AtomikSocialFlow/";

    private readonly IVideoTransferService _transferService = transferService;

    /// <summary>Transfers <paramref name="video" /> to <paramref name="device" />.</summary>
    public async Task<Result<DeviceVideoReference>> ExecuteAsync(
        DeviceInfo device, VideoAsset video, IProgress<TransferProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(video);

        var remoteFileName = RemoteFileNameSanitizer.BuildUniqueRemoteFileName(video.FileName);
        var result = await _transferService.TransferAsync(device, video, remoteFileName, progress, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return MapTransferError(result.Error);
        }

        if (result.Value.SizeBytes != video.SizeBytes)
        {
            return new Error("Transfer.SizeMismatch", "The transferred file size does not match the source file.");
        }

        return result.Value;
    }

    private static Error MapTransferError(Error error) =>
        error.Code.Contains("DeviceLost", StringComparison.OrdinalIgnoreCase)
            ? new Error("Device.Lost", error.Message)
            : error;
}
