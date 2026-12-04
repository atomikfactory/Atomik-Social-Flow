namespace AtomikSocialFlow.Domain;

/// <summary>The last automated milestone a "Prepare Short" run has reached. Always reflects the
/// last *achieved* step; see <see cref="WorkflowStatus" /> for whether the run is currently
/// running, paused, or finished.</summary>
public enum WorkflowState
{
    /// <summary>No device connected yet.</summary>
    Disconnected = 0,

    /// <summary>A device is connected and authorized.</summary>
    DeviceConnected = 1,

    /// <summary>A video has been selected and validated.</summary>
    VideoSelected = 2,

    /// <summary>The video has been pushed to the device and is visible to MediaStore.</summary>
    VideoTransferred = 3,

    /// <summary>The target platform's app has been opened.</summary>
    PlatformAppOpened = 4,

    /// <summary>The platform's short/reel creator has been opened.</summary>
    CreatorOpened = 5,

    /// <summary>The transferred video has been picked inside the platform's creator.</summary>
    VideoSelectedInPlatform = 6,

    /// <summary>Selecting catalog music through the platform's native picker.</summary>
    MusicSelection = 7,

    /// <summary>Applying and verifying the original/added-music volume balance.</summary>
    AudioConfiguration = 8,

    /// <summary>Entering the title and description.</summary>
    MetadataEntry = 9,

    /// <summary>The short is ready; the automation stops here. No automated successor exists.</summary>
    ReadyForReview = 10,

    /// <summary>Recorded only via the user's own <see cref="WorkflowTrigger.UserMarkedPublished" /> action;
    /// never reached automatically.</summary>
    ManualPublish = 11,

    /// <summary>The platform's own Save-draft control was tapped after the review screen was confirmed and
    /// the app left its creation flow (FR-13). Terminal; reachable only from <see cref="ReadyForReview" />
    /// via <see cref="WorkflowTrigger.DraftSaved" />, and only when the run was started with
    /// <see cref="RunFinish.SaveDraft" />. Not a publish.</summary>
    DraftSaved = 12,

    /// <summary>FR-20: the platform accepted a verified scheduled release; the Short stays non-public until
    /// <see cref="ShortDraft.Release" />. Terminal; reachable only from <see cref="ReadyForReview" /> via
    /// <see cref="WorkflowTrigger.ReleaseScheduled" />, and only when the run was started with
    /// <see cref="RunFinish.ScheduleRelease" /> on a platform with <see cref="PlatformCapabilities.SupportsScheduledRelease" />.</summary>
    ReleaseScheduled = 13,
}
