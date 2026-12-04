namespace AtomikSocialFlow.Domain;

/// <summary>What a given <see cref="Domain.Platform" /> supports; drives capability-gated
/// behaviour in the workflow engine and metadata validation. <paramref name="RestrictsVisibility" />
/// (FR-14, "keep it private if in doubt") means the automation forces the platform's most private
/// visibility before the review screen and the engine refuses <see cref="WorkflowState.ReadyForReview" />
/// until that visibility has been read back. <paramref name="SupportsScheduledRelease" /> (FR-20, docs/plan/12)
/// means the platform's own scheduled-release control can be driven and read back, enabling
/// <see cref="RunFinish.ScheduleRelease" />.</summary>
public sealed record PlatformCapabilities(
    Platform Platform,
    bool SupportsMusicSelection,
    bool SupportsAudioMixing,
    bool SupportsTitle,
    bool SupportsDescription,
    bool SupportsDrafts,
    bool SupportsManualReview,
    int TitleMaxLength,
    int DescriptionMaxLength,
    VideoConstraints VideoConstraints,
    bool RestrictsVisibility = false,
    bool SupportsScheduledRelease = false);
