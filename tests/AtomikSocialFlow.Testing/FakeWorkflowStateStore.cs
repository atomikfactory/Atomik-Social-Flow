using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An in-memory <see cref="IWorkflowStateStore" /> keeping only the latest snapshot, like
/// the real single-file JSON store.</summary>
public sealed class FakeWorkflowStateStore : IWorkflowStateStore
{
    private WorkflowSnapshot? _latest;

    /// <summary>Every snapshot ever saved, in call order (the real store only keeps the latest; this
    /// history is for test assertions).</summary>
    public List<WorkflowSnapshot> SaveHistory { get; } = [];

    /// <inheritdoc />
    public Task<Result> SaveAsync(WorkflowSnapshot snapshot, CancellationToken cancellationToken)
    {
        _latest = snapshot;
        SaveHistory.Add(snapshot);
        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<Result<WorkflowSnapshot?>> LoadLatestAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<WorkflowSnapshot?>.Success(_latest));

    /// <inheritdoc />
    public Task<Result> ClearAsync(Guid runId, CancellationToken cancellationToken)
    {
        if (_latest?.RunId == runId)
        {
            _latest = null;
        }

        return Task.FromResult(Result.Success());
    }

    /// <summary>Seeds the store as if <paramref name="snapshot" /> had already been saved.</summary>
    public void Seed(WorkflowSnapshot snapshot) => _latest = snapshot;
}
