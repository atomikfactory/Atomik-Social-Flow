using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>FR-20 (docs/plan/12 §3.4): the only automated step after <see cref="WorkflowState.ReadyForReview" /> that can
/// end in the platform's final control being tapped. Added only when the run was started with
/// <see cref="RunFinish.ScheduleRelease" /> on a platform with <see cref="PlatformCapabilities.SupportsScheduledRelease" />.
///
/// <para>Safety: the schedule is re-checked against the clock right before the port is called (a review that sat open
/// can push it inside <see cref="ReleaseSchedule.MinimumLeadTime" />), and the port is called at most once per run.
/// <see cref="WorkflowStepContext.ReleaseAttempted" /> is set before the call and never cleared, so every route that
/// would re-run this step (the engine's unlock retry after a failure on a locked phone, a resume, a retry after a
/// failed or cancelled call) finds it set and pauses instead of tapping again. Any outcome after the call that is not a
/// confirmed schedule is a pause, never a <see cref="StepOutcome.Failed" />, because a failure would offer a retry.</para></summary>
internal sealed class ScheduleReleaseStep(Func<DateTimeOffset> now) : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.ScheduleRelease";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.ReleaseScheduled];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        if (context.ReleaseAttempted)
        {
            return Pause("The scheduled release was already attempted in this run, and whether the final control was tapped is unknown, so it will not be tried again.", tapped: null);
        }

        var schedule = context.Draft.Release;
        if (schedule is null)
        {
            return new StepOutcome.Failed(new WorkflowError(
                "Workflow.ReleaseMissing", "The run is set to schedule the release but has no release time.", WorkflowState.ReadyForReview, null));
        }

        if (!schedule.IsStillValidAt(now()))
        {
            return Pause(
                "The release time is now less than 15 minutes away, so nothing was scheduled and the platform's final control was NOT tapped.",
                tapped: false);
        }

        context.ReleaseAttempted = true;
        Result<ReleaseOutcome> result;
        try
        {
            result = await context.Automation.ScheduleReleaseAsync(context.Session!, schedule, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return Pause($"The scheduled release stopped with an error ({ex.GetType().Name}: {ex.Message}).", tapped: null);
        }

        if (result.IsFailure)
        {
            return Pause($"The scheduled release failed ({result.Error.Message}).", tapped: null);
        }

        return result.Value switch
        {
            ReleaseOutcome.Scheduled => new StepOutcome.Completed(),
            ReleaseOutcome.Held held => Pause($"The schedule could not be verified ({held.Reason}).", tapped: false),
            ReleaseOutcome.TappedUnconfirmed unconfirmed => Pause($"The schedule was verified and set, but leaving the creation flow could not be confirmed ({unconfirmed.Reason}).", tapped: true),
            _ => new StepOutcome.Failed(new WorkflowError(
                "Workflow.ReleaseUnsupported", "The platform reported scheduled release as unsupported.", WorkflowState.ReadyForReview, null)),
        };
    }

    /// <summary>Continue after the manual action means the user finished or checked the schedule by hand; the run
    /// completes with a warning and nothing is tapped again.</summary>
    public override Task<StepOutcome> VerifyAsync(WorkflowStepContext context, ManualActionRequest pendingAction, CancellationToken cancellationToken) =>
        Task.FromResult<StepOutcome>(new StepOutcome.CompletedWithWarning(
            "Scheduled release confirmed by the user, not read back by the app. Check the Short's schedule in YouTube Studio."));

    private static StepOutcome.ManualActionRequired Pause(string what, bool? tapped)
    {
        var tap = tapped switch
        {
            true => "The final control WAS tapped.",
            false => "The final control was NOT tapped.",
            null => "The final control may have been tapped (it is unknown), so check the phone and YouTube Studio before doing anything.",
        };
        var next = tapped == false
            ? "Set the schedule yourself on the phone if you still want it, then continue."
            : "Check on the phone and in YouTube Studio that the Short is scheduled exactly once (do not submit it again), then continue.";
        return new StepOutcome.ManualActionRequired(new ManualActionRequest(
            ManualActionKind.ScheduleRelease,
            "Check the scheduled release",
            $"{what} {tap} {next} The app will not tap it again.",
            null,
            WorkflowState.ReadyForReview));
    }
}
