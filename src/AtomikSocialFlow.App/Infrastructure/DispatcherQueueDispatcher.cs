using AtomikSocialFlow.Presentation;
using Microsoft.UI.Dispatching;

namespace AtomikSocialFlow.App.Infrastructure;

/// <summary>The real <see cref="IDispatcher" />: marshals onto the window's UI thread via
/// <see cref="DispatcherQueue" />. Runs the callback inline when already on that thread (WinUI's
/// <c>TryEnqueue</c> would otherwise defer it a turn even when unnecessary).</summary>
public sealed class DispatcherQueueDispatcher(DispatcherQueue dispatcherQueue) : IDispatcher
{
    /// <inheritdoc />
    public void RunOnUi(Action action)
    {
        ArgumentNullException.ThrowIfNull(action);

        if (dispatcherQueue.HasThreadAccess)
        {
            action();
            return;
        }

        dispatcherQueue.TryEnqueue(() => action());
    }
}
