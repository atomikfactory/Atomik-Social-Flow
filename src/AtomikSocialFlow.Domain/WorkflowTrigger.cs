namespace AtomikSocialFlow.Domain;

/// <summary>An event that drives (or, for the last three, interrupts) a <see cref="WorkflowState" /> transition.</summary>
public enum WorkflowTrigger
{
    /// <summary>A device became connected and authorized.</summary>
    DeviceDetected = 0,

    /// <summary>The selected video passed validation.</summary>
    VideoValidated = 1,

    /// <summary>The video finished transferring to the device.</summary>
    TransferCompleted = 2,

    /// <summary>The platform app was opened.</summary>
    AppOpened = 3,

    /// <summary>The platform's creator screen was opened.</summary>
    CreatorOpened = 4,

    /// <summary>The transferred video was picked inside the creator.</summary>
    VideoPicked = 5,

    /// <summary>The engine reached the point where music selection would run; capability-driven
    /// skipping decides the actual next state.</summary>
    MusicStepEntered = 6,

    /// <summary>Music was selected, automatically or with manual assistance.</summary>
    MusicSelected = 7,

    /// <summary>The audio mix was applied, verified or manually confirmed.</summary>
    AudioConfigured = 8,

    /// <summary>Title and description were entered.</summary>
    MetadataEntered = 9,

    /// <summary>The user recorded, from the UI, that they published manually. The only trigger
    /// that reaches <see cref="WorkflowState.ManualPublish" />.</summary>
    UserMarkedPublished = 10,

    /// <summary>The device disconnected mid-run. Does not change <see cref="WorkflowState" />;
    /// sets <see cref="WorkflowStatus.Failed" />.</summary>
    DeviceLost = 11,

    /// <summary>A step failed for a reason other than device loss. Does not change
    /// <see cref="WorkflowState" />; sets <see cref="WorkflowStatus.Failed" />.</summary>
    StepFailed = 12,

    /// <summary>The user cancelled the run. Does not change <see cref="WorkflowState" />; sets
    /// <see cref="WorkflowStatus.Cancelled" />.</summary>
    Cancelled = 13,

    /// <summary>The platform confirmed the draft was saved (FR-13); moves <see cref="WorkflowState.ReadyForReview" />
    /// to <see cref="WorkflowState.DraftSaved" />. Raised only by the SaveDraft step.</summary>
    DraftSaved = 14,

    /// <summary>A failed music selection was recovered by leaving the platform's music picker instead of
    /// stopping the run (docs/plan/11, user decision 2026-09-28): moves
    /// <see cref="WorkflowState.MusicSelection" /> straight to <see cref="WorkflowState.MetadataEntry" />,
    /// skipping <see cref="WorkflowState.AudioConfiguration" /> too (there is no added music to balance)
    /// regardless of <see cref="PlatformCapabilities.SupportsAudioMixing" />. Raised only by the engine,
    /// never by a step's own <see cref="WorkflowTrigger" /> list.</summary>
    MusicSkipped = 15,

    /// <summary>FR-20: the platform confirmed a verified scheduled release; moves <see cref="WorkflowState.ReadyForReview" />
    /// to <see cref="WorkflowState.ReleaseScheduled" />. Raised only by the ScheduleRelease step.</summary>
    ReleaseScheduled = 16,
}
