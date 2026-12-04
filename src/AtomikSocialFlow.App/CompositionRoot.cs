using AtomikSocialFlow.App.Infrastructure;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.DependencyInjection;
using AtomikSocialFlow.Infrastructure.Diagnostics;
using AtomikSocialFlow.Infrastructure.Logging;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Platforms.Android.Instagram;
using AtomikSocialFlow.Platforms.Android.TikTok;
using AtomikSocialFlow.Platforms.Android.YouTube;
using AtomikSocialFlow.Presentation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.UI.Xaml;

namespace AtomikSocialFlow.App;

/// <summary>The app's single composition root. Wires the layers bottom-up: Application core, every
/// infrastructure implementation, then Presentation's view models, then the WinUI-specific
/// abstractions (<see cref="IDispatcher" />, <see cref="IFilePicker" />, <see cref="IShellLauncher" />,
/// <see cref="IFixtureRecorder" />) that only this project can implement.</summary>
public static class CompositionRoot
{
    /// <summary>Registers every service the app needs. <paramref name="window" /> is the main
    /// window, needed up front because <see cref="WinUiFilePicker" /> and
    /// <see cref="DispatcherQueueDispatcher" /> must be bound to it (an unpackaged app has no
    /// implicit owner window / UI-thread dispatcher to discover later).</summary>
    public static void Configure(IServiceCollection services, Window window)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(window);

        services.AddApplicationCore();
        services.AddPresentation();

        // ASF_DATA_ROOT redirects the whole data folder (settings, catalog, logs, diagnostics): used
        // by the UI end-to-end tests so they never touch the user's real catalog, and handy for a
        // portable setup. Unset: %LOCALAPPDATA%\AtomikSocialFlow (docs/configuration.md).
        var dataRoot = Environment.GetEnvironmentVariable("ASF_DATA_ROOT");
        var paths = string.IsNullOrWhiteSpace(dataRoot) ? new AppDataPaths() : new AppDataPaths(dataRoot);

        // Debug by default (docs/diagnostics.md): almost everything the platform automations log is
        // at Debug, so a file log at Information alone says nothing about why a step failed in the
        // field. ASF_LOG_LEVEL overrides it (e.g. back down to "Information") for a quieter/smaller log.
        var logLevel = LoggingSetup.ResolveMinimumLevel(Environment.GetEnvironmentVariable(LoggingSetup.LogLevelEnvironmentVariable));
        services.AddInfrastructureLogging(paths, logLevel);
        services.AddInfrastructure(paths);

        // Both settings below are read synchronously from settings.json before ISettingsStore is
        // wired into DI, because their consumers (AdbLocator, AddYouTubeAndroid's options) take
        // their configuration once at composition time and never re-read it. A restart is required
        // to pick up a later change (SettingsPage says so).
        var startupSettings = ReadStartupSettings(paths);
        services.AddAdbInfrastructure(options => options.AdbPathOverride = startupSettings.AdbPathOverride);
        var discardExistingDraftOnEntry = startupSettings.DiscardExistingDraftOnEntry;

        // Platform automations. Each platform registers its IMobilePlatformAutomation under its own
        // selector catalog, matcher and mixer types; the registry resolves them by Platform and the
        // Prepare page lists whatever is registered here.
        services.AddYouTubeAndroid(options =>
        {
            options.SelectorOverrideDirectory = paths.SelectorsDirectory;
            options.DiscardExistingDraftOnEntry = discardExistingDraftOnEntry;
        });
        services.AddInstagramAndroid(options =>
        {
            options.SelectorOverrideDirectory = paths.SelectorsDirectory;
            options.DiscardExistingDraftOnEntry = discardExistingDraftOnEntry;
        });
        services.AddTikTokAndroid(options =>
        {
            options.SelectorOverrideDirectory = paths.SelectorsDirectory;
            options.DiscardExistingDraftOnEntry = discardExistingDraftOnEntry;
        });

        services.AddSingleton(paths);
        services.AddSingleton<FixtureRecorder>();
        services.AddSingleton<IFixtureRecorder, FixtureRecorderAdapter>();
        services.AddSingleton<IShellLauncher, ShellLauncher>();
        services.AddSingleton<IFilePicker>(_ => new WinUiFilePicker(window));

        // Overrides AddPresentation's ImmediateDispatcher default with the real UI-thread dispatcher.
        services.AddSingleton<IDispatcher>(_ => new DispatcherQueueDispatcher(window.DispatcherQueue));
    }

    /// <summary>Reads <c>settings.json</c> directly (no DI container exists yet at this point in
    /// startup) for the options that must be known at composition time: the adb path override and
    /// the "discard existing drafts" switch. Falls back to the defaults (no override, never discard a
    /// draft) when the file is missing or unreadable.</summary>
    private static AppSettings ReadStartupSettings(AppDataPaths paths)
    {
        var store = new JsonSettingsStore(
            paths.SettingsFilePath, new AtomikSocialFlow.Infrastructure.SystemClock(), NullLogger<JsonSettingsStore>.Instance);
        var result = store.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return result.IsSuccess ? result.Value : AppSettings.CreateDefault();
    }
}
