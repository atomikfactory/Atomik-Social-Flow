namespace AtomikSocialFlow.Application;

/// <summary>The run status of a <see cref="PrepareBatchWorkflow" />, orthogonal to which platform is
/// currently in progress (<see cref="PrepareBatchWorkflow.CurrentPlatform" />/
/// <see cref="PrepareBatchWorkflow.CurrentIndex" />).</summary>
public enum BatchStatus
{
    /// <summary>Not started.</summary>
    Idle = 0,

    /// <summary>The current platform's "Prepare Short" run is actively executing.</summary>
    Running = 1,

    /// <summary>The current platform's run paused on a manual action inside the inner
    /// <see cref="PrepareShortWorkflow" /> (e.g. music not found); <see cref="PrepareBatchWorkflow.PendingAction" />
    /// describes it, and <see cref="PrepareBatchWorkflow.ResumeAsync" /> re-verifies it.</summary>
    Paused = 2,

    /// <summary>The current platform reached <c>ReadyForReview</c> (the run was started with
    /// <c>RunFinish.StopAtReview</c>): the phone shows that platform's review screen and this type
    /// waits for the user to publish it by hand, then say Continue (or Skip it, or Cancel the rest
    /// of the batch). Nothing here checks whether the user published, and nothing taps anything —
    /// the name describes what the *user* is doing on the phone, not an action this type performs.</summary>
    AwaitingUserPublish = 3,

    /// <summary>The current platform's run failed; the user chooses Continue (move on), Retry (rerun
    /// this platform), or Cancel (stop the batch).</summary>
    AwaitingUserDecision = 4,

    /// <summary>Every platform has been processed (completed, skipped, or failed-and-continued-past);
    /// <see cref="PrepareBatchWorkflow.Results" /> holds the summary.</summary>
    Completed = 5,

    /// <summary>The user cancelled the batch; platforms not yet reached (and the one in progress, if
    /// it had not resolved yet) are recorded <see cref="BatchPlatformOutcome.NotStarted" />.</summary>
    Cancelled = 6,
}
