namespace AtomikSocialFlow.Domain;

/// <summary>The validated input to a "Prepare Short" run: a platform, the video to publish, an
/// optional music selection, the audio mix, and the metadata. Constructed only via
/// <see cref="Create" />, which enforces platform/capability consistency.</summary>
public sealed record ShortDraft
{
    private ShortDraft(Platform platform, VideoAsset video, MusicSelection? music, AudioMix audioMix, PublishMetadata metadata, RunFinish finish, ReleaseSchedule? release)
    {
        Platform = platform;
        Video = video;
        Music = music;
        AudioMix = audioMix;
        Metadata = metadata;
        Finish = finish;
        Release = release;
    }

    /// <summary>The target platform.</summary>
    public Platform Platform { get; }

    /// <summary>The video to prepare.</summary>
    public VideoAsset Video { get; }

    /// <summary>The chosen catalog music, or null when none was selected.</summary>
    public MusicSelection? Music { get; }

    /// <summary>The original/added-music volume balance.</summary>
    public AudioMix AudioMix { get; }

    /// <summary>The title and description.</summary>
    public PublishMetadata Metadata { get; }

    /// <summary>How the run ends after the review screen (FR-13). <see cref="RunFinish.StopAtReview" /> by default.</summary>
    public RunFinish Finish { get; }

    /// <summary>FR-20 (docs/plan/12): when the Short goes public. Set exactly when <see cref="Finish" /> is
    /// <see cref="RunFinish.ScheduleRelease" />; null otherwise.</summary>
    public ReleaseSchedule? Release { get; }

    /// <summary>Builds a draft, validating that <paramref name="platform" /> matches
    /// <paramref name="capabilities" /> and that a music selection is only present when
    /// <see cref="PlatformCapabilities.SupportsMusicSelection" /> is true.</summary>
    public static Result<ShortDraft> Create(
        Platform platform,
        VideoAsset video,
        MusicSelection? music,
        AudioMix audioMix,
        PublishMetadata metadata,
        PlatformCapabilities capabilities,
        RunFinish finish = RunFinish.StopAtReview,
        ReleaseSchedule? release = null)
    {
        ArgumentNullException.ThrowIfNull(video);
        ArgumentNullException.ThrowIfNull(audioMix);
        ArgumentNullException.ThrowIfNull(metadata);
        ArgumentNullException.ThrowIfNull(capabilities);

        if (capabilities.Platform != platform)
        {
            return new Error("ShortDraft.PlatformMismatch", "The capabilities do not describe the requested platform.");
        }

        if (music is not null && !capabilities.SupportsMusicSelection)
        {
            return new Error("ShortDraft.MusicNotSupported", "This platform does not support music selection.");
        }

        if (finish == RunFinish.SaveDraft && !capabilities.SupportsDrafts)
        {
            return new Error("ShortDraft.DraftsNotSupported", "This platform does not support saving a draft; the run can only stop at the review screen.");
        }

        if (finish == RunFinish.ScheduleRelease && !capabilities.SupportsScheduledRelease)
        {
            return new Error("ShortDraft.ScheduledReleaseNotSupported", "This platform does not support scheduling the release of a Short.");
        }

        if (finish == RunFinish.ScheduleRelease && release is null)
        {
            return new Error("ShortDraft.ReleaseRequired", "Scheduling a release needs a release time.");
        }

        if (finish != RunFinish.ScheduleRelease && release is not null)
        {
            return new Error("ShortDraft.ReleaseNotExpected", "A release time is only accepted when the run finishes by scheduling the release.");
        }

        return new ShortDraft(platform, video, music, audioMix, metadata, finish, release);
    }
}
