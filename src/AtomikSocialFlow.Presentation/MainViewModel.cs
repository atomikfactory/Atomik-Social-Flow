namespace AtomikSocialFlow.Presentation;

/// <summary>Composition root for the app's view models: one instance per view model, held for the
/// lifetime of the main window.</summary>
public sealed class MainViewModel
{
    /// <summary>Creates the view model, composing every page's view model.</summary>
    public MainViewModel(
        PlatformSelectionViewModel platformSelection,
        DeviceViewModel device,
        VideoViewModel video,
        MusicViewModel music,
        AudioMixViewModel audioMix,
        MetadataViewModel metadata,
        WorkflowViewModel workflow,
        DiagnosticsViewModel diagnostics,
        SettingsViewModel settings,
        ScheduleReleaseViewModel scheduleRelease)
    {
        PlatformSelection = platformSelection;
        Device = device;
        Video = video;
        Music = music;
        AudioMix = audioMix;
        Metadata = metadata;
        Workflow = workflow;
        Diagnostics = diagnostics;
        Settings = settings;
        ScheduleRelease = scheduleRelease;
    }

    /// <summary>The Prepare page's platform-choice/finish-choice view model (docs/plan/09-tiktok-instagram.md §5.1/§5.2).</summary>
    public PlatformSelectionViewModel PlatformSelection { get; }

    /// <summary>The Device panel's view model.</summary>
    public DeviceViewModel Device { get; }

    /// <summary>The video drop zone / picker's view model.</summary>
    public VideoViewModel Video { get; }

    /// <summary>The music catalog / picker's view model.</summary>
    public MusicViewModel Music { get; }

    /// <summary>The audio mix inputs' view model.</summary>
    public AudioMixViewModel AudioMix { get; }

    /// <summary>The title/description inputs' view model.</summary>
    public MetadataViewModel Metadata { get; }

    /// <summary>The Prepare Short progress/action/failure panels' view model.</summary>
    public WorkflowViewModel Workflow { get; }

    /// <summary>The developer diagnostics page's view model.</summary>
    public DiagnosticsViewModel Diagnostics { get; }

    /// <summary>The Settings page's view model.</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>The Prepare page's "Schedule YouTube release" section (FR-20, docs/plan/12).</summary>
    public ScheduleReleaseViewModel ScheduleRelease { get; }

    /// <summary>Loads settings/catalog/default mix and checks for a resumable session. Does not
    /// start observing devices; callers start <see cref="DeviceViewModel.ObserveAsync" /> themselves
    /// so they control its lifetime (it runs until the app closes).</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await PlatformSelection.LoadAsync(cancellationToken);
        await Settings.LoadAsync(cancellationToken);
        await AudioMix.LoadDefaultsAsync(cancellationToken);
        await Music.RefreshAsync(cancellationToken);
        await Workflow.CheckForResumableSessionAsync(cancellationToken);
    }
}
