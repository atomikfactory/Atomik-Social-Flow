using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>User-editable app settings, persisted locally.</summary>
public sealed record AppSettings(
    string? AdbPathOverride,
    AudioMix DefaultAudioMix,
    string? LastDeviceSerial,
    IReadOnlyDictionary<Platform, VideoConstraints> ValidationOverrides,
    bool DiscardExistingDraftOnEntry = false,
    // FR-13/docs/plan/09 §5.1: the platform(s) - ordered, phase 1 always exactly one - the Prepare
    // page's picker remembers, and how the last run was told to finish. Nullable so an older
    // settings.json (saved before these fields existed) round-trips through JsonSettingsStore without
    // them; CreateDefault below is what a fresh install, or a file missing these fields, resolves to.
    IReadOnlyList<Platform>? LastPlatforms = null,
    RunFinish LastFinish = RunFinish.StopAtReview)
{
    /// <summary>Defaults used when no settings file exists yet.</summary>
    public static AppSettings CreateDefault() =>
        new(null, AudioMix.Default, null, new Dictionary<Platform, VideoConstraints>(),
            DiscardExistingDraftOnEntry: false, LastPlatforms: [Platform.YouTube], LastFinish: RunFinish.StopAtReview);
}

/// <summary>Loads and saves <see cref="AppSettings" />.</summary>
public interface ISettingsStore
{
    /// <summary>Loads the current settings, or defaults when none have been saved yet.</summary>
    Task<Result<AppSettings>> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Persists <paramref name="settings" />.</summary>
    Task<Result> SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}
