using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Selects catalog music through the platform's native picker (VideoSelectedInPlatform/
/// MusicSelection -&gt; AudioConfiguration or MetadataEntry). Pauses with a
/// <see cref="ManualActionKind.SelectMusic" /> action when the automatic search does not confidently
/// resolve a match; never trusts a resumed "Continue" without re-verifying first.</summary>
internal sealed class MusicSelectionStep : IWorkflowStep
{
    public string LabelKey => "Workflow.Step.SelectMusic";

    public IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.MusicSelected];

    public async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var selection = context.Draft.Music!;
        var result = await context.Automation.SelectMusicAsync(context.Session!, selection, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return Fail(result.Error);
        }

        return result.Value switch
        {
            MusicSelectionOutcome.Selected => new StepOutcome.Completed(),
            MusicSelectionOutcome.NotFound notFound => new StepOutcome.ManualActionRequired(BuildManualAction(selection, notFound.Candidates)),
            MusicSelectionOutcome.Ambiguous ambiguous => new StepOutcome.ManualActionRequired(BuildManualAction(selection, ambiguous.Candidates)),
            _ => Fail(new Error("Music.Unsupported", "The platform reported music selection as unsupported.")),
        };
    }

    public async Task<StepOutcome> VerifyAsync(WorkflowStepContext context, ManualActionRequest pendingAction, CancellationToken cancellationToken)
    {
        var selection = context.Draft.Music!;
        var result = await context.Automation.VerifyMusicSelectedAsync(context.Session!, selection, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return Fail(result.Error);
        }

        return result.Value switch
        {
            MusicVerification.Verified => new StepOutcome.Completed(),
            MusicVerification.Unverifiable u => new StepOutcome.CompletedWithWarning(
                $"Music selection could not be verified ({u.Reason}); continuing on user confirmation."),
            _ => new StepOutcome.StillPending(pendingAction),
        };
    }

    private static ManualActionRequest BuildManualAction(MusicSelection selection, IReadOnlyList<string> candidates) => new(
        ManualActionKind.SelectMusic,
        "Select music",
        $"Search for \"{selection.Track.DisplayName}\" in the music picker and select it, then continue.",
        selection.Track.DisplayName,
        WorkflowState.MusicSelection,
        candidates);

    // CA1859: returns the StepOutcome base type on purpose — callers use it interchangeably with
    // the other outcome cases in a switch expression, per IWorkflowStep's contract.
#pragma warning disable CA1859
    private static StepOutcome Fail(Error error) =>
        new StepOutcome.Failed(
            error.Code.Contains("DeviceLost", StringComparison.OrdinalIgnoreCase)
                ? new WorkflowError("Device.Lost", error.Message, WorkflowState.MusicSelection, null)
                : new WorkflowError(error.Code, error.Message, WorkflowState.MusicSelection, null));
#pragma warning restore CA1859
}
