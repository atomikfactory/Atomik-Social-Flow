namespace AtomikSocialFlow.Application;

/// <summary>Cancels a running or paused workflow.</summary>
// CA1822: kept as an instance method for symmetry with the other use case classes and DI
// registration, even though this one currently has no dependencies to inject.
#pragma warning disable CA1822
public sealed class CancelWorkflowUseCase
{
    /// <summary>Cancels <paramref name="workflow" />.</summary>
    public Task ExecuteAsync(PrepareShortWorkflow workflow)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        return workflow.CancelAsync();
    }
}
#pragma warning restore CA1822
