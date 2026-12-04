using System.Globalization;

namespace AtomikSocialFlow.Domain;

/// <summary>The pure, table-driven transition function for <see cref="WorkflowState" />. Capability
/// flags decide whether the music and audio-mix states are visited. The only trigger that reaches
/// <see cref="WorkflowState.ManualPublish" /> is <see cref="WorkflowTrigger.UserMarkedPublished" />,
/// and <see cref="WorkflowState.ReadyForReview" /> has no automated successor except the capability-gated
/// <see cref="WorkflowState.DraftSaved" /> (FR-13) and <see cref="WorkflowState.ReleaseScheduled" /> (FR-20) (FR-12, R9).</summary>
public static class WorkflowStateMachine
{
    /// <summary>Computes the next <see cref="WorkflowState" /> for <paramref name="trigger" /> fired
    /// from <paramref name="from" />, given <paramref name="capabilities" />. Returns a
    /// <c>Workflow.InvalidTransition</c> error for any (state, trigger) pair not in the table,
    /// including <see cref="WorkflowTrigger.DeviceLost" />, <see cref="WorkflowTrigger.StepFailed" />
    /// and <see cref="WorkflowTrigger.Cancelled" />, which affect <see cref="WorkflowStatus" /> only
    /// and are handled by the workflow engine, not by this state table.</summary>
    public static Result<WorkflowState> Next(WorkflowState from, WorkflowTrigger trigger, PlatformCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);

        return (from, trigger) switch
        {
            (WorkflowState.Disconnected, WorkflowTrigger.DeviceDetected) =>
                WorkflowState.DeviceConnected,

            (WorkflowState.DeviceConnected, WorkflowTrigger.VideoValidated) =>
                WorkflowState.VideoSelected,

            (WorkflowState.VideoSelected, WorkflowTrigger.TransferCompleted) =>
                WorkflowState.VideoTransferred,

            (WorkflowState.VideoTransferred, WorkflowTrigger.AppOpened) =>
                WorkflowState.PlatformAppOpened,

            (WorkflowState.PlatformAppOpened, WorkflowTrigger.CreatorOpened) =>
                WorkflowState.CreatorOpened,

            (WorkflowState.CreatorOpened, WorkflowTrigger.VideoPicked) =>
                WorkflowState.VideoSelectedInPlatform,

            (WorkflowState.VideoSelectedInPlatform, WorkflowTrigger.MusicStepEntered) =>
                AfterVideoSelectedInPlatform(capabilities),

            (WorkflowState.MusicSelection, WorkflowTrigger.MusicSelected) =>
                capabilities.SupportsAudioMixing ? WorkflowState.AudioConfiguration : WorkflowState.MetadataEntry,

            // docs/plan/11 (user decision 2026-09-28): a failed music step that recovered by leaving the
            // picker skips AudioConfiguration too — there is no added music to balance — whatever
            // SupportsAudioMixing says, unlike the ordinary MusicSelected transition just above.
            (WorkflowState.MusicSelection, WorkflowTrigger.MusicSkipped) =>
                WorkflowState.MetadataEntry,

            (WorkflowState.AudioConfiguration, WorkflowTrigger.AudioConfigured) =>
                WorkflowState.MetadataEntry,

            (WorkflowState.MetadataEntry, WorkflowTrigger.MetadataEntered) =>
                WorkflowState.ReadyForReview,

            (WorkflowState.ReadyForReview, WorkflowTrigger.UserMarkedPublished) =>
                WorkflowState.ManualPublish,

            // FR-13: the only automated step after the review screen, and only when the platform offers drafts.
            (WorkflowState.ReadyForReview, WorkflowTrigger.DraftSaved) when capabilities.SupportsDrafts =>
                WorkflowState.DraftSaved,

            // FR-20 (docs/plan/12): the one guarded exception, only on a platform whose scheduled-release
            // control can be driven and read back. ReleaseScheduled is terminal.
            (WorkflowState.ReadyForReview, WorkflowTrigger.ReleaseScheduled) when capabilities.SupportsScheduledRelease =>
                WorkflowState.ReleaseScheduled,

            _ => Result<WorkflowState>.Failure(new Error(
                "Workflow.InvalidTransition",
                string.Create(CultureInfo.InvariantCulture, $"No transition from {from} on trigger {trigger}."))),
        };
    }

    private static WorkflowState AfterVideoSelectedInPlatform(PlatformCapabilities capabilities)
    {
        if (capabilities.SupportsMusicSelection)
        {
            return WorkflowState.MusicSelection;
        }

        return capabilities.SupportsAudioMixing ? WorkflowState.AudioConfiguration : WorkflowState.MetadataEntry;
    }
}
