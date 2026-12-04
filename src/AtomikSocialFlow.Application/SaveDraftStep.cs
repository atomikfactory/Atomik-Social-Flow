using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>FR-13: the only automated step after <see cref="WorkflowState.ReadyForReview" />, added only
/// when the run was started with <see cref="RunFinish.SaveDraft" /> on a platform that supports drafts.
/// Taps the platform's own Save-draft control through <see cref="IMobilePlatformAutomation.SaveDraftAsync" />
/// and ends the run in <see cref="WorkflowState.DraftSaved" />. Saving a draft is not publishing.</summary>
internal sealed class SaveDraftStep : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.SaveDraft";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.DraftSaved];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var result = await context.Automation.SaveDraftAsync(context.Session!, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return MapFailure(result.Error, WorkflowState.ReadyForReview);
        }

        return result.Value switch
        {
            DraftOutcome.Saved => new StepOutcome.Completed(),
            DraftOutcome.Unverified unverified => new StepOutcome.ManualActionRequired(new ManualActionRequest(
                ManualActionKind.SaveDraft,
                "Save the draft",
                $"The draft could not be confirmed as saved ({unverified.Reason}). Save it on the phone with the app's own Save-draft control, then continue.",
                null,
                WorkflowState.ReadyForReview)),
            _ => new StepOutcome.Failed(new WorkflowError(
                "Workflow.DraftsUnsupported", "The platform reported drafts as unsupported.", WorkflowState.ReadyForReview, null)),
        };
    }

    /// <summary>Continue after the manual action means the user saved the draft by hand; the run completes
    /// with a warning rather than re-tapping anything.</summary>
    public override Task<StepOutcome> VerifyAsync(WorkflowStepContext context, ManualActionRequest pendingAction, CancellationToken cancellationToken) =>
        Task.FromResult<StepOutcome>(new StepOutcome.CompletedWithWarning("Draft save confirmed by the user, not read back from the phone."));
}
