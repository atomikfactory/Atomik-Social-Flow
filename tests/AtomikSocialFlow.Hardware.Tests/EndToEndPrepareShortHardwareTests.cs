using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.DependencyInjection;
using AtomikSocialFlow.Platforms.Android.YouTube;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Hardware.Tests;

/// <summary>
/// Drives the real <see cref="PrepareShortWorkflow"/> against the attached phone with the production
/// service composition (ADB, YouTube automation, JSON persistence in a temporary folder). The run must end
/// at <see cref="WorkflowState.ReadyForReview"/> with the YouTube upload-details screen showing; nothing is
/// ever published. Requires <c>ASF_HARDWARE=1</c> and <c>ASF_HARDWARE_VIDEO=&lt;local mp4 path&gt;</c>.
/// The phone must be unlocked and awake. The YouTube app may keep a draft of the test clip afterwards.
/// </summary>
[Trait("Category", "Hardware")]
// One shared collection: every class drives the same phone, so they must never run in parallel.
[Collection("Phone")]
public sealed class EndToEndPrepareShortHardwareTests
{
    private const string SkipReason = "Set ASF_HARDWARE=1 and ASF_HARDWARE_VIDEO=<mp4 path> with an unlocked device attached.";

    private static bool Enabled =>
        Environment.GetEnvironmentVariable("ASF_HARDWARE") == "1"
        && File.Exists(Environment.GetEnvironmentVariable("ASF_HARDWARE_VIDEO"));

    [Fact]
    public async Task PrepareShort_WithFindableTrack_EndsAtReadyForReviewWithoutPublishing()
    {
        if (!Enabled)
        {
            Assert.Skip(SkipReason);
            return;
        }

        var videoPath = Environment.GetEnvironmentVariable("ASF_HARDWARE_VIDEO")!;
        var tempRoot = Path.Combine(Path.GetTempPath(), "asf-hw-" + Guid.NewGuid().ToString("N"));
        using var provider = BuildProvider(tempRoot);
        var ct = new CancellationTokenSource(TimeSpan.FromMinutes(6)).Token;

        var serial = await ResolveSerialAsync(provider, ct);
        var capabilities = YouTubeCapabilities.Value;

        var selectVideo = provider.GetRequiredService<SelectVideoUseCase>();
        var selection = await selectVideo.ExecuteAsync(videoPath, capabilities.VideoConstraints, ct);
        selection.IsSuccess.ShouldBeTrue(selection.IsFailure ? selection.Error.ToString() : string.Empty);
        selection.Value.Validation.IsValid.ShouldBeTrue();

        // "Crowd Noise" by "atomik circus" was observed in YouTube's sound search results during the UI survey
        // (docs/plan/07-youtube-ui-survey.md), so the automatic match is expected to succeed here.
        var track = new MusicTrack("hw-crowd-noise", "Atomik Circus", "Crowd Noise");
        var music = MusicSelection.Create(track, MusicSelectionMode.Automatic);
        var metadata = PublishMetadata.Create(
            "ASF hardware run - do not publish",
            "Automated end-to-end run of Atomik Social Flow.\nLine two #shorts",
            capabilities).Value;
        var draft = ShortDraft.Create(Platform.YouTube, selection.Value.Asset, music, AudioMix.Default, metadata, capabilities).Value;

        var workflow = provider.GetRequiredService<PrepareShortWorkflow>();
        var events = new List<WorkflowProgress>();
        workflow.Progress += (_, progress) => events.Add(progress);

        var result = await workflow.RunAsync(new PrepareShortRequest(serial, draft), null, ct);

        var log = string.Join(Environment.NewLine, events.Select(e => $"{e.Timestamp:HH:mm:ss} {e.State} {e.Status} {e.StepLabelKey} {e.Message}"));
        result.IsSuccess.ShouldBeTrue($"{(result.IsFailure ? result.Error.ToString() : string.Empty)} | diagnostics: {workflow.LastError?.DiagnosticsPath}{Environment.NewLine}{log}");
        workflow.Status.ShouldBe(WorkflowStatus.Completed, log);
        workflow.State.ShouldBe(WorkflowState.ReadyForReview, log);

        var automation = provider.GetRequiredService<IPlatformAutomationRegistry>().Get(Platform.YouTube).Value;
        var screen = await automation.DetectCurrentScreenAsync(new PlatformSession(serial, Platform.YouTube), ct);
        screen.IsSuccess.ShouldBeTrue();
        screen.Value.Name.ShouldBe("UploadDetailsReadyForReview");
    }

    private static ServiceProvider BuildProvider(string tempRoot)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(new TestOutputLoggerProvider()));
        services.AddApplicationCore();
        var paths = new AppDataPaths(tempRoot);
        services.AddInfrastructure(paths);
        services.AddAdbInfrastructure();
        // Drafts left behind by earlier interrupted test runs are test artefacts; let the automation start over.
        services.AddYouTubeAndroid(o => o.DiscardExistingDraftOnEntry = true);
        return services.BuildServiceProvider();
    }

    private static async Task<string> ResolveSerialAsync(ServiceProvider provider, CancellationToken ct)
    {
        var configured = Environment.GetEnvironmentVariable("ASF_HARDWARE_SERIAL");
        if (!string.IsNullOrEmpty(configured))
        {
            return configured;
        }

        var adb = provider.GetRequiredService<Infrastructure.Adb.Abstractions.IAdbClient>();
        var devices = await adb.ListDevicesAsync(ct);
        devices.IsSuccess.ShouldBeTrue();
        var authorized = devices.Value.FirstOrDefault(d => d.State == DeviceState.Device);
        authorized.ShouldNotBeNull("No authorized device attached.");
        return authorized.Serial;
    }

    /// <summary>Writes log lines to the test console so a failed hardware run is diagnosable from the output.</summary>
    private sealed class TestOutputLoggerProvider : ILoggerProvider
    {
        public ILogger CreateLogger(string categoryName) => new ConsoleLineLogger(categoryName);

        public void Dispose()
        {
        }

        private sealed class ConsoleLineLogger(string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                Console.WriteLine($"[{logLevel}] {category}: {formatter(state, exception)}{(exception is null ? string.Empty : " " + exception.Message)}");
        }
    }
}
