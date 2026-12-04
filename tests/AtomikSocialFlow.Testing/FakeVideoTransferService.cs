using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IVideoTransferService" /> that simulates a chunked push: reports progress
/// in <see cref="ProgressSteps" /> increments, honours cancellation between chunks, and can be
/// scripted to fail (e.g. with a device-lost error) at a given step.</summary>
public sealed class FakeVideoTransferService : IVideoTransferService
{
    /// <summary>How many progress notifications to emit before completing.</summary>
    public int ProgressSteps { get; set; } = 4;

    /// <summary>When set, transfer fails with this error after emitting <see cref="FailAtStep" /> progress steps.</summary>
    public Error? FailureToReturn { get; set; }

    /// <summary>The 1-based progress step at which <see cref="FailureToReturn" /> is returned.</summary>
    public int FailAtStep { get; set; } = 1;

    /// <summary>Raised once per progress step so a test can trigger cancellation mid-transfer.</summary>
    public event Action<TransferProgress>? StepReported;

    /// <summary>When set, each step blocks on this gate (observing the cancellation token passed to
    /// <see cref="TransferAsync" />) instead of just yielding, so a test can deterministically hold
    /// the transfer open until it cancels — no timing races.</summary>
    public SemaphoreSlim? ContinueGate { get; set; }

    /// <summary>Every call's arguments, in call order.</summary>
    public List<(DeviceInfo Device, VideoAsset Video, string RemoteFileName)> Calls { get; } = [];

    /// <inheritdoc />
    public async Task<Result<DeviceVideoReference>> TransferAsync(
        DeviceInfo device, VideoAsset video, string remoteFileName, IProgress<TransferProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(video);
        Calls.Add((device, video, remoteFileName));

        for (var step = 1; step <= ProgressSteps; step++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var bytes = video.SizeBytes * step / ProgressSteps;
            var current = new TransferProgress(bytes, video.SizeBytes);
            progress?.Report(current);
            StepReported?.Invoke(current);

            if (FailureToReturn is { } error && step == FailAtStep)
            {
                return Result<DeviceVideoReference>.Failure(error);
            }

            if (ContinueGate is { } gate)
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await Task.Yield();
            }
        }

        var remotePath = "/sdcard/Movies/AtomikSocialFlow/" + remoteFileName;
        return new DeviceVideoReference(remotePath, "123", "content://media/external/video/media/123", video.SizeBytes);
    }
}
