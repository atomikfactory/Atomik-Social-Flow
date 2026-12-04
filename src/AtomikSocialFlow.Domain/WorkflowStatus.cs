namespace AtomikSocialFlow.Domain;

/// <summary>The run status of a workflow, orthogonal to <see cref="WorkflowState" />.</summary>
public enum WorkflowStatus
{
    /// <summary>Not started.</summary>
    Idle = 0,

    /// <summary>Actively executing steps.</summary>
    Running = 1,

    /// <summary>Waiting for a user action (see the run's pending <c>ManualActionRequest</c>).</summary>
    Paused = 2,

    /// <summary>Reached <see cref="WorkflowState.ReadyForReview" />.</summary>
    Completed = 3,

    /// <summary>A step failed; diagnostics were captured.</summary>
    Failed = 4,

    /// <summary>The user cancelled the run.</summary>
    Cancelled = 5,
}
