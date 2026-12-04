using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Persists and loads the single latest <see cref="WorkflowSnapshot" /> used to resume a
/// paused or interrupted run.</summary>
public interface IWorkflowStateStore
{
    /// <summary>Persists <paramref name="snapshot" />, replacing any previously saved snapshot.</summary>
    Task<Result> SaveAsync(WorkflowSnapshot snapshot, CancellationToken cancellationToken);

    /// <summary>The most recently saved snapshot, or null when none exists.</summary>
    Task<Result<WorkflowSnapshot?>> LoadLatestAsync(CancellationToken cancellationToken);

    /// <summary>Deletes the saved snapshot for <paramref name="runId" />, if any.</summary>
    Task<Result> ClearAsync(Guid runId, CancellationToken cancellationToken);
}
