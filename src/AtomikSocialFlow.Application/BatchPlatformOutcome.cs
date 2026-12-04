using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>What happened to one platform in a <see cref="PrepareBatchWorkflow" /> run.</summary>
public abstract record BatchPlatformOutcome
{
    private BatchPlatformOutcome()
    {
    }

    /// <summary>The platform's run reached <c>ReadyForReview</c> (the batch was started with
    /// <c>RunFinish.StopAtReview</c>). The user publishes, or does not, on the phone; the batch never
    /// checks which.</summary>
    public sealed record ReadyForReview : BatchPlatformOutcome;

    /// <summary>The platform's run ended in <c>DraftSaved</c> (the batch was started with
    /// <c>RunFinish.SaveDraft</c>).</summary>
    public sealed record DraftSaved : BatchPlatformOutcome;

    /// <summary>The platform's run ended in <c>ReleaseScheduled</c> (the draft was built with
    /// <c>RunFinish.ScheduleRelease</c>, FR-20 / docs/plan/12): the Short is scheduled on the platform, or the user
    /// finished or confirmed that by hand after a <c>ScheduleRelease</c> pause (see <see cref="BatchPlatformResult.Warnings" />).
    /// The batch moves on without waiting for the user, like <see cref="DraftSaved" />.</summary>
    public sealed record ReleaseScheduled : BatchPlatformOutcome;

    /// <summary>The user skipped this platform: either it was paused on an inner manual action (the
    /// inner run was cancelled), or its review screen was showing and the user chose not to continue
    /// with it through the batch.</summary>
    public sealed record Skipped : BatchPlatformOutcome;

    /// <summary>The platform's run failed with <paramref name="Error" />.</summary>
    public sealed record Failed(WorkflowError Error) : BatchPlatformOutcome;

    /// <summary>The batch ended (completed past it, or was cancelled) before this platform's run began.</summary>
    public sealed record NotStarted : BatchPlatformOutcome;
}

/// <summary>One platform's outcome in a batch's summary (<see cref="PrepareBatchWorkflow.Results" />).
/// <paramref name="Warnings" /> (docs/plan/11) is the inner run's own <see cref="PrepareShortWorkflow.Warnings" />
/// snapshotted when this platform's outcome was recorded — e.g. "Music not added on TikTok: ..." after a
/// music step recovered by leaving the picker instead of failing the run; empty for a platform with no
/// warnings, or one the batch has not reached yet.</summary>
public sealed record BatchPlatformResult(Platform Platform, BatchPlatformOutcome Outcome, IReadOnlyList<string> Warnings);
