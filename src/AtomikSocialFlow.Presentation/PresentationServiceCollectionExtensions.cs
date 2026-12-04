using Microsoft.Extensions.DependencyInjection;

namespace AtomikSocialFlow.Presentation;

/// <summary>DI registration for the Presentation layer: every view model and the
/// <see cref="ImmediateDispatcher" /> default. Callers must separately register
/// <see cref="IFilePicker" />, <see cref="IShellLauncher" />, and <see cref="IFixtureRecorder" />
/// (WinUI-specific, from <c>AtomikSocialFlow.App</c>), and override <see cref="IDispatcher" /> with
/// a real UI-thread dispatcher before showing a window.</summary>
public static class PresentationServiceCollectionExtensions
{
    /// <summary>Registers every view model in this assembly.</summary>
    public static IServiceCollection AddPresentation(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IDispatcher, ImmediateDispatcher>();

        // Singletons, deliberately: the app has one window for its lifetime, and WorkflowViewModel
        // composes the Device/Video/Music/AudioMix/Metadata view models and listens to their
        // PropertyChanged for its Prepare guard. As transients, WorkflowViewModel received its own
        // private copies while the page bound to MainViewModel's copies, so the guard never saw the
        // user connect a device, pick a video or type a title and Prepare stayed disabled (first
        // end-user install, 2026-09-22). AddPresentation_SharesOneInstanceOfEachChildViewModel guards this.
        services.AddSingleton<PlatformSelectionViewModel>();
        services.AddSingleton<DeviceViewModel>();
        services.AddSingleton<VideoViewModel>();
        services.AddSingleton<MusicViewModel>();
        services.AddSingleton<AudioMixViewModel>();
        services.AddSingleton<MetadataViewModel>();
        services.AddSingleton<ILocalTimeZone, SystemLocalTimeZone>();
        services.AddSingleton<ScheduleReleaseViewModel>();
        services.AddSingleton<WorkflowViewModel>();
        services.AddSingleton<DiagnosticsViewModel>();
        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<MainViewModel>();

        return services;
    }
}
