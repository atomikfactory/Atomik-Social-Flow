using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.TestSupport;

/// <summary>
/// A minimal, purpose-built <see cref="IAdbClient" /> test double for this project's own tests
/// (<see cref="Diagnostics.DiagnosticsBundleWriterTests" />, <see cref="Diagnostics.FixtureRecorderTests" />).
/// Every result is configurable via a public field; members this project's code under test never
/// calls throw <see cref="NotSupportedException" /> so an unexpected call fails loudly.
/// </summary>
public sealed class StubAdbClient : IAdbClient
{
    public Result<Screenshot> ScreenshotResult { get; set; } = new Error("Test.NotConfigured", "ScreenshotResult not configured.");

    public Result<UiHierarchy> HierarchyResult { get; set; } = new Error("Test.NotConfigured", "HierarchyResult not configured.");

    public Result<string> ActivityResult { get; set; } = new Error("Test.NotConfigured", "ActivityResult not configured.");

    public Result<ShellResult> ShellResult { get; set; } = new Error("Test.NotConfigured", "ShellResult not configured.");

    public List<(string Serial, ShellCommand Command)> ShellCalls { get; } = [];

    public Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken cancellationToken) =>
        Task.FromResult(ScreenshotResult);

    public Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken cancellationToken) =>
        Task.FromResult(HierarchyResult);

    public Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken cancellationToken) =>
        Task.FromResult(ActivityResult);

    public Task<Result<ShellResult>> ExecuteShellAsync(
        string serial, ShellCommand command, AdbOptions? options, CancellationToken cancellationToken)
    {
        ShellCalls.Add((serial, command));
        return Task.FromResult(ShellResult);
    }

    public Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(string serial, CancellationToken cancellationToken) =>
        Task.FromResult(Result<RawScreenshot>.Failure(new Error("Adb.NoScreenshot", "StubAdbClient has no pixels.")));

    public Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync(CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result<PushResult>> PushFileAsync(
        string serial, string localPath, string remotePath, IProgress<TransferProgress>? progress, AdbOptions? options,
        CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? options, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> SendTapAsync(string serial, UiPoint point, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> SendSwipeAsync(string serial, UiPoint startPoint, UiPoint endPoint, TimeSpan duration, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> SendTextAsync(string serial, string text, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");

    public Task<Result> PressKeyCombinationAsync(string serial, IReadOnlyList<AndroidKey> keys, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Not configured for this test double.");
}
