using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Enters title/description and navigates to the final review screen
/// (MetadataEntry -&gt; ReadyForReview). Never taps Publish; <see cref="ReviewReadiness.Ready" />
/// simply means that screen is now showing.</summary>
internal sealed class MetadataEntryStep : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.EnterMetadata";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.MetadataEntered];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var metadataResult = await context.Automation.EnterMetadataAsync(context.Session!, context.Draft.Metadata, cancellationToken)
            .ConfigureAwait(false);
        if (metadataResult.IsFailure)
        {
            return MapFailure(metadataResult.Error, WorkflowState.MetadataEntry);
        }

        if (metadataResult.Value is MetadataOutcome.PartiallyEntered missing)
        {
            return new StepOutcome.ManualActionRequired(new ManualActionRequest(
                ManualActionKind.EnterText,
                "Complete metadata",
                $"These fields could not be entered automatically: {string.Join(", ", missing.Missing)}. Enter them, then continue.",
                null,
                WorkflowState.MetadataEntry));
        }

        // FR-14 ("keep it private if in doubt"): on a platform that restricts visibility, the review screen is
        // not reached until the most private option has been read back. Never proceed on the default.
        if (context.Automation.Capabilities.RestrictsVisibility
            && metadataResult.Value is MetadataOutcome.Entered entered
            && string.IsNullOrWhiteSpace(entered.VerifiedVisibility))
        {
            return new StepOutcome.ManualActionRequired(new ManualActionRequest(
                ManualActionKind.SetVisibility,
                "Set the visibility to private",
                "The post's visibility could not be confirmed as the platform's most private option. Set it on the phone "
                + "(YouTube: Private, Instagram: Audience Close Friends), then continue.",
                null,
                WorkflowState.MetadataEntry));
        }

        var reviewResult = await context.Automation.NavigateToReviewAsync(context.Session!, cancellationToken).ConfigureAwait(false);
        if (reviewResult.IsFailure)
        {
            return MapFailure(reviewResult.Error, WorkflowState.MetadataEntry);
        }

        return reviewResult.Value switch
        {
            ReviewReadiness.Ready => new StepOutcome.Completed(),
            ReviewReadiness.NotReady notReady => new StepOutcome.Failed(
                new WorkflowError("Workflow.NotReadyForReview", notReady.Reason, WorkflowState.MetadataEntry, null)),
            _ => new StepOutcome.Failed(new WorkflowError("Workflow.NotReadyForReview", "Unknown review readiness.", WorkflowState.MetadataEntry, null)),
        };
    }
}
