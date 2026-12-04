using System.Text.Json;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.DependencyInjection;
using AtomikSocialFlow.Platforms.Android;
using AtomikSocialFlow.Platforms.Android.Instagram;
using AtomikSocialFlow.Platforms.Android.TikTok;
using AtomikSocialFlow.Platforms.Android.YouTube;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Hardware.Tests;

/// <summary>
/// Runs the real <see cref="PrepareShortWorkflow" /> for one platform (<c>ASF_HARDWARE_PLATFORM</c> = YouTube,
/// TikTok or Instagram) against the attached phone and requires it to reach <see cref="WorkflowState.ReadyForReview" />
/// with no manual action. Nothing is ever published. Every log line (Debug and up) and every progress event goes
/// to <c>ASF_HARDWARE_LOG</c> when set; wherever the run stops, the screen dump and screenshot are saved next to it.
/// Inputs: <c>ASF_HARDWARE_VIDEO</c> (required), <c>ASF_HARDWARE_METADATA</c> (optional JSON file
/// <c>{"title": "...", "description": "..."}</c>, so real-world text with line breaks and non-ASCII characters can
/// be replayed), <c>ASF_HARDWARE_TRACK</c> (optional <c>Artist|Title</c>, default "Atomik Circus|Godzilla").
/// Uses the production draft policy (stop at a leftover draft, never discard) unless
/// <c>ASF_HARDWARE_DISCARD=1</c>, which is only safe on a dedicated test phone.
/// <c>ASF_HARDWARE_FAIL_MUSIC=1</c> (docs/plan/11-music-failure-continues.md) wraps the configured
/// platform's automation in <see cref="MusicFailureInjectingAutomation" /> so <c>SelectMusicAsync</c>
/// always fails, exercising the engine's music-failure-skips-to-caption path
/// (<c>PrepareShortWorkflow.TryContinueAfterMusicFailureAsync</c>) on the real phone; the run must still
/// reach <see cref="WorkflowState.ReadyForReview" /> with no manual action, with exactly one
/// "Music not added on" warning recorded.
/// </summary>
[Trait("Category", "Hardware")]
// One shared collection: every class drives the same phone, so they must never run in parallel.
[Collection("Phone")]
public sealed class PlatformRunHardwareTests
{
    private const string SkipReason = "Set ASF_HARDWARE=1, ASF_HARDWARE_PLATFORM=<YouTube|TikTok|Instagram> and ASF_HARDWARE_VIDEO=<mp4 path> with an unlocked device attached.";

    private static bool Enabled =>
        Environment.GetEnvironmentVariable("ASF_HARDWARE") == "1"
        && Enum.TryParse<Platform>(Environment.GetEnvironmentVariable("ASF_HARDWARE_PLATFORM"), ignoreCase: true, out _)
        && File.Exists(Environment.GetEnvironmentVariable("ASF_HARDWARE_VIDEO"));

    [Fact]
    public async Task PrepareShort_OnConfiguredPlatform_EndsAtReadyForReviewWithoutManualAction()
    {
        if (!Enabled)
        {
            Assert.Skip(SkipReason);
            return;
        }

        var platform = Enum.Parse<Platform>(Environment.GetEnvironmentVariable("ASF_HARDWARE_PLATFORM")!, ignoreCase: true);
        var logPath = Environment.GetEnvironmentVariable("ASF_HARDWARE_LOG");
        using var log = new LineLog(logPath);
        var tempRoot = Path.Combine(Path.GetTempPath(), "asf-hw-" + Guid.NewGuid().ToString("N"));
        var failMusic = Environment.GetEnvironmentVariable("ASF_HARDWARE_FAIL_MUSIC") == "1";
        using var provider = BuildProvider(tempRoot, log, Environment.GetEnvironmentVariable("ASF_HARDWARE_DISCARD") == "1", platform, failMusic);
        var ct = new CancellationTokenSource(TimeSpan.FromMinutes(8)).Token;

        var adb = provider.GetRequiredService<IAdbClient>();
        var serial = await ResolveSerialAsync(adb, ct);
        var capabilities = provider.GetRequiredService<IPlatformAutomationRegistry>().Get(platform).Value.Capabilities;

        var selection = await provider.GetRequiredService<SelectVideoUseCase>()
            .ExecuteAsync(Environment.GetEnvironmentVariable("ASF_HARDWARE_VIDEO")!, capabilities.VideoConstraints, ct);
        selection.IsSuccess.ShouldBeTrue(selection.IsFailure ? selection.Error.ToString() : string.Empty);

        var (title, description) = ReadMetadata();
        // Same mapping as the Prepare page (MetadataViewModel.BuildFor): a caption-only platform gets the Description box.
        if (!capabilities.SupportsDescription)
        {
            (title, description) = (string.IsNullOrEmpty(description) ? title : description, string.Empty);
        }

        var metadata = PublishMetadata.Create(title, description, capabilities);
        metadata.IsSuccess.ShouldBeTrue(metadata.IsFailure ? metadata.Error.ToString() : string.Empty);
        var trackParts = (Environment.GetEnvironmentVariable("ASF_HARDWARE_TRACK") is { Length: > 0 } configured ? configured : "Atomik Circus|Godzilla").Split('|');
        var track = new MusicTrack("hw-track", trackParts[0], trackParts[1]);
        var music = capabilities.SupportsMusicSelection ? MusicSelection.Create(track, MusicSelectionMode.Automatic) : null;
        var draft = ShortDraft.Create(platform, selection.Value.Asset, music, AudioMix.Default, metadata.Value, capabilities);
        draft.IsSuccess.ShouldBeTrue(draft.IsFailure ? draft.Error.ToString() : string.Empty);

        var workflow = provider.GetRequiredService<PrepareShortWorkflow>();
        workflow.Progress += (_, p) => log.Write($"PROGRESS {p.State} {p.Status} {p.StepLabelKey} {p.Message}");
        log.Write($"RUN {platform} on {serial}: title '{title}', description {description?.Length ?? 0} chars, track '{track.DisplayName}'"
            + (failMusic ? " (ASF_HARDWARE_FAIL_MUSIC=1: music selection will be injected to fail)" : string.Empty));

        var result = await workflow.RunAsync(new PrepareShortRequest(serial, draft.Value), null, ct);

        var outcome = $"status {workflow.Status}, state {workflow.State}, error {workflow.LastError?.Code}: {workflow.LastError?.Message}, "
            + $"pending {workflow.PendingAction?.Kind}: {workflow.PendingAction?.Instructions}, warnings [{string.Join(" | ", workflow.Warnings)}]";
        log.Write("END " + outcome);
        await CaptureAsync(adb, serial, logPath, ct);

        result.IsSuccess.ShouldBeTrue(outcome);
        workflow.Status.ShouldBe(WorkflowStatus.Completed, outcome);
        workflow.State.ShouldBe(WorkflowState.ReadyForReview, outcome);

        if (failMusic)
        {
            workflow.Warnings.Count.ShouldBe(1, outcome);
            workflow.Warnings[0].ShouldContain("Music not added on");
        }
    }

    private static (string Title, string? Description) ReadMetadata()
    {
        if (Environment.GetEnvironmentVariable("ASF_HARDWARE_METADATA") is { Length: > 0 } path)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            var root = document.RootElement;
            return (root.GetProperty("title").GetString()!, root.TryGetProperty("description", out var d) ? d.GetString() : null);
        }

        return ("ASF hardware run - do not publish", "Automated end-to-end run of Atomik Social Flow.\nLine two #shorts");
    }

    private static async Task CaptureAsync(IAdbClient adb, string serial, string? logPath, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(logPath))
        {
            return;
        }

        var stem = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(logPath))!, Path.GetFileNameWithoutExtension(logPath));
        var dump = await adb.DumpUiHierarchyAsync(serial, ct);
        if (dump.IsSuccess)
        {
            await File.WriteAllTextAsync(stem + "-end.xml", dump.Value.RawXml, ct);
        }

        var shot = await adb.TakeScreenshotAsync(serial, ct);
        if (shot.IsSuccess)
        {
            await File.WriteAllBytesAsync(stem + "-end.png", shot.Value.Png.ToArray(), ct);
        }
    }

    private static ServiceProvider BuildProvider(string tempRoot, LineLog log, bool discard, Platform platform, bool failMusic)
    {
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(log));
        services.AddApplicationCore();
        services.AddInfrastructure(new AppDataPaths(tempRoot));
        services.AddAdbInfrastructure();
        services.AddYouTubeAndroid(o => o.DiscardExistingDraftOnEntry = discard);
        services.AddInstagramAndroid(o => o.DiscardExistingDraftOnEntry = discard);
        services.AddTikTokAndroid(o => o.DiscardExistingDraftOnEntry = discard);

        if (failMusic)
        {
            InjectMusicFailure(services, platform);
        }

        return services.BuildServiceProvider();
    }

    /// <summary>ASF_HARDWARE_FAIL_MUSIC=1: replaces the <see cref="IMobilePlatformAutomation" />
    /// registration <see cref="PlatformAutomationRegistry" /> resolves for <paramref name="platform" />
    /// with a <see cref="MusicFailureInjectingAutomation" /> wrapping the real one — built with
    /// <see cref="ActivatorUtilities" /> from the same DI container so it gets the real constructor
    /// dependencies (selector catalog, matcher, mixer, logger, options) — so the run exercises the
    /// engine's music-failure-skips-to-caption path against the real phone.</summary>
    private static void InjectMusicFailure(ServiceCollection services, Platform platform)
    {
        var concreteType = platform switch
        {
            Platform.YouTube => typeof(YouTubeAndroidAutomation),
            Platform.TikTok => typeof(TikTokAndroidAutomation),
            Platform.Instagram => typeof(InstagramAndroidAutomation),
            _ => throw new NotSupportedException($"No automation type mapped for platform '{platform}'."),
        };

        var descriptor = services.LastOrDefault(d => d.ServiceType == typeof(IMobilePlatformAutomation) && d.ImplementationType == concreteType)
            ?? throw new InvalidOperationException($"No IMobilePlatformAutomation registration found for '{concreteType.Name}'; cannot inject a music failure.");

        services.Remove(descriptor);
        services.AddSingleton<IMobilePlatformAutomation>(sp =>
        {
            var real = (IMobilePlatformAutomation)ActivatorUtilities.CreateInstance(sp, concreteType);
            return platform == Platform.TikTok
                ? new MusicFailureInjectingAutomation(real, sp.GetRequiredService<IUiDriverFactory>(), sp.GetRequiredService<TikTokSelectorCatalog>())
                : new MusicFailureInjectingAutomation(real);
        });
    }

    private static async Task<string> ResolveSerialAsync(IAdbClient adb, CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable("ASF_HARDWARE_SERIAL") is { Length: > 0 } configured)
        {
            return configured;
        }

        var devices = await adb.ListDevicesAsync(ct);
        devices.IsSuccess.ShouldBeTrue();
        var authorized = devices.Value.FirstOrDefault(d => d.State == DeviceState.Device);
        authorized.ShouldNotBeNull("No authorized device attached.");
        return authorized.Serial;
    }

    /// <summary>Writes every log line to the console and, when a path is given, to that file (flushed per line).</summary>
    private sealed class LineLog : ILoggerProvider
    {
        private readonly StreamWriter? _file;
        private readonly Lock _gate = new();

        public LineLog(string? path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                _file = new StreamWriter(path, append: false) { AutoFlush = true };
            }
        }

        public void Write(string line)
        {
            var stamped = $"{DateTimeOffset.Now:HH:mm:ss.fff} {line}";
            lock (_gate)
            {
                Console.WriteLine(stamped);
                _file?.WriteLine(stamped);
            }
        }

        public ILogger CreateLogger(string categoryName) => new LineLogger(this, categoryName);

        public void Dispose() => _file?.Dispose();

        private sealed class LineLogger(LineLog owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Debug;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                owner.Write($"[{logLevel}] {category[(category.LastIndexOf('.') + 1)..]}: {formatter(state, exception)}{(exception is null ? string.Empty : " " + exception)}");
        }
    }
}
