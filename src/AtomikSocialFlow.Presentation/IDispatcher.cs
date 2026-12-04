namespace AtomikSocialFlow.Presentation;

/// <summary>Abstracts marshalling a callback onto the UI thread. Every UI-bound mutation a
/// ViewModel makes from a background continuation (device stream, workflow progress event) goes
/// through this, so production code depends on WinUI's <c>DispatcherQueue</c> only through this
/// seam. <see cref="ImmediateDispatcher" /> is the synchronous stand-in used by tests and by any
/// caller that is already on the right thread.</summary>
public interface IDispatcher
{
    /// <summary>Runs <paramref name="action" /> on the UI thread, or immediately when the
    /// implementation has no thread affinity to honour.</summary>
    void RunOnUi(Action action);
}

/// <summary>Runs every callback synchronously, in place. Used by unit tests (no WinUI dispatcher
/// available) and as a safe default before a real dispatcher is wired up.</summary>
public sealed class ImmediateDispatcher : IDispatcher
{
    /// <inheritdoc />
    public void RunOnUi(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);
        action();
    }
}
