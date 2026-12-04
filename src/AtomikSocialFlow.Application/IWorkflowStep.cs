using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>A single ordered step of <see cref="PrepareShortWorkflow" />, mapped to one
/// <see cref="WorkflowTrigger" /> in the state table.</summary>
internal interface IWorkflowStep
{
    /// <summary>A localization key the UI maps to platform-specific display text.</summary>
    string LabelKey { get; }

    /// <summary>The trigger(s) <see cref="WorkflowStateMachine" /> applies, in order, once this step
    /// completes. Almost always one trigger; <c>SelectVideoInPlatformStep</c> applies two, since the
    /// state table's routing-only transition out of VideoSelectedInPlatform (capability-driven
    /// Music/Audio skipping) is not itself backed by a separate device call.</summary>
    IReadOnlyList<WorkflowTrigger> Triggers { get; }

    /// <summary>Runs the step.</summary>
    Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken);

    /// <summary>Re-checks a pending manual action after the user says Continue. The default
    /// implementation (used by steps that never pause) treats resume as an immediate completion.</summary>
    Task<StepOutcome> VerifyAsync(WorkflowStepContext context, ManualActionRequest pendingAction, CancellationToken cancellationToken);
}
