using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>What a single <see cref="IWorkflowStep" /> invocation resulted in.</summary>
internal abstract record StepOutcome
{
    private StepOutcome()
    {
    }

    /// <summary>The step finished; the engine advances to the next <see cref="WorkflowState" />.</summary>
    public sealed record Completed : StepOutcome;

    /// <summary>The step finished but could not be fully verified; the engine advances and logs a warning.</summary>
    public sealed record CompletedWithWarning(string Message) : StepOutcome;

    /// <summary>The step needs a user action before it can proceed; the engine pauses.</summary>
    public sealed record ManualActionRequired(ManualActionRequest Action) : StepOutcome;

    /// <summary>A resume verification did not confirm the pending action; the engine stays paused.</summary>
    public sealed record StillPending(ManualActionRequest Action) : StepOutcome;

    /// <summary>The step failed; the engine captures diagnostics and reports <c>Failed</c>.</summary>
    public sealed record Failed(WorkflowError Error) : StepOutcome;
}
