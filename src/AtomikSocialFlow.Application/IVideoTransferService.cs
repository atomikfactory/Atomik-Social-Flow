using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Pushes a video to a device, makes it visible to MediaStore, and verifies the transfer.
/// The <c>remoteFileName</c> parameter below is the already-sanitized, unique file name computed by
/// <c>TransferVideoUseCase</c> (see its <c>RemoteDirectory</c> constant for the fixed target
/// directory) — the implementation only needs to push it there and confirm it.</summary>
public interface IVideoTransferService
{
    /// <summary>Transfers <paramref name="video" /> to <paramref name="device" /> as <paramref name="remoteFileName" />,
    /// reporting progress on <paramref name="progress" /> when supplied.</summary>
    Task<Result<DeviceVideoReference>> TransferAsync(
        DeviceInfo device, VideoAsset video, string remoteFileName, IProgress<TransferProgress>? progress, CancellationToken cancellationToken);
}
