using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Diagnostics;
using AtomikSocialFlow.Infrastructure.Logging;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Infrastructure.Tests.TestSupport;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.Diagnostics;

public sealed class DiagnosticsBundleWriterTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();
    private readonly StubAdbClient _adbClient = new();
    private readonly RingBufferLogSink _ringBuffer = new();

    private AppDataPaths Paths => new(_root);

    private DiagnosticsBundleWriter CreateWriter(IWorkflowStateStore? workflowStateStore = null) => new(
        Paths,
        _adbClient,
        _clock,
        workflowStateStore ?? new JsonWorkflowStateStore(Path.Combine(_root, "state", "workflow.json"), _clock, NullLogger<JsonWorkflowStateStore>.Instance),
        _ringBuffer,
        NullLogger<DiagnosticsBundleWriter>.Instance);

    private static DiagnosticsContext CreateContext(string? deviceSerial = "SERIAL1") =>
        new(Guid.NewGuid(), WorkflowState.MusicSelection, deviceSerial, "step failed for testing");

    [Fact]
    public async Task CaptureAsync_AllCapturesSucceed_WritesEveryExpectedFile()
    {
        _adbClient.ScreenshotResult = new Screenshot(new byte[] { 1, 2, 3 }, 1080, 1920);
        _adbClient.HierarchyResult = new UiHierarchy(
            new UiNode(0, "root", "pkg", "id/root", string.Empty, string.Empty, default, false, true, false, false, false, false, false, []),
            0, "<hierarchy/>");
        _adbClient.ActivityResult = "com.google.android.youtube/.HomeActivity";
        var writer = CreateWriter();

        var result = await writer.CaptureAsync(CreateContext(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var folder = result.Value;
        File.Exists(Path.Combine(folder, "screenshot.png")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "hierarchy.xml")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "activity.txt")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "workflow-state.json")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "adb-log.txt")).ShouldBeTrue();
        File.Exists(Path.Combine(folder, "summary.md")).ShouldBeTrue();
    }

    [Fact]
    public async Task CaptureAsync_FolderName_UsesTimestampAndStep()
    {
        var writer = CreateWriter();

        var result = await writer.CaptureAsync(CreateContext(), TestContext.Current.CancellationToken);

        Path.GetFileName(result.Value).ShouldBe($"{_clock.UtcNow:yyyyMMdd-HHmmss}-{WorkflowState.MusicSelection}");
    }

    [Fact]
    public async Task CaptureAsync_NoDeviceConnected_StillWritesPartialBundle()
    {
        var writer = CreateWriter();

        var result = await writer.CaptureAsync(CreateContext(deviceSerial: null), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        File.Exists(Path.Combine(result.Value, "screenshot.png")).ShouldBeFalse();
        File.Exists(Path.Combine(result.Value, "summary.md")).ShouldBeTrue();
        var summary = await File.ReadAllTextAsync(Path.Combine(result.Value, "summary.md"), TestContext.Current.CancellationToken);
        summary.ShouldContain("FAILED");
        summary.ShouldContain("screenshot.png");
    }

    [Fact]
    public async Task CaptureAsync_AdbCallsFail_NeverThrowsAndStillWritesSummary()
    {
        _adbClient.ScreenshotResult = new Error("Adb.CommandFailed", "boom");
        _adbClient.HierarchyResult = new Error("Adb.CommandFailed", "boom");
        _adbClient.ActivityResult = new Error("Adb.CommandFailed", "boom");
        var writer = CreateWriter();

        var result = await writer.CaptureAsync(CreateContext(), TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var summary = await File.ReadAllTextAsync(Path.Combine(result.Value, "summary.md"), TestContext.Current.CancellationToken);
        summary.ShouldContain("[FAILED] screenshot.png");
        summary.ShouldContain("[FAILED] hierarchy.xml");
        summary.ShouldContain("[FAILED] activity.txt");
    }

    [Fact]
    public async Task CaptureAsync_AdbLogFile_ContainsRingBufferLines()
    {
        _ringBuffer.Emit(new Serilog.Events.LogEvent(
            DateTimeOffset.UtcNow, Serilog.Events.LogEventLevel.Information, null,
            new Serilog.Parsing.MessageTemplateParser().Parse("hello from ring buffer"), []));
        var writer = CreateWriter();

        var result = await writer.CaptureAsync(CreateContext(deviceSerial: null), TestContext.Current.CancellationToken);

        var adbLog = await File.ReadAllTextAsync(Path.Combine(result.Value, "adb-log.txt"), TestContext.Current.CancellationToken);
        adbLog.ShouldContain("hello from ring buffer");
    }

    [Fact]
    public async Task CaptureAsync_SummaryContent_IncludesReasonStepDeviceAndTimestamp()
    {
        var context = CreateContext();
        var writer = CreateWriter();

        var result = await writer.CaptureAsync(context, TestContext.Current.CancellationToken);

        var summary = await File.ReadAllTextAsync(Path.Combine(result.Value, "summary.md"), TestContext.Current.CancellationToken);
        summary.ShouldContain(context.Reason);
        summary.ShouldContain(context.RunId.ToString());
        summary.ShouldContain("SERIAL1");
        summary.ShouldContain(WorkflowState.MusicSelection.ToString());
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
