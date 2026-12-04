using AtomikSocialFlow.Application;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IScreenRotationLock" /> that only counts: how often it was acquired and released,
/// and whether it is held right now. <see cref="OnAcquire" /> runs inside <see cref="AcquireAsync" /> (before the
/// lock counts as held), so a test can do something while the lock is being acquired, e.g. cancel the run.</summary>
public sealed class FakeScreenRotationLock : IScreenRotationLock
{
    /// <summary>Acquire and release events in order: <c>"acquire"</c> and <c>"release"</c>.</summary>
    public List<string> Events { get; } = [];

    /// <summary>Times <see cref="AcquireAsync" /> was called.</summary>
    public int AcquireCount { get; private set; }

    /// <summary>Times a handle was disposed for the first time.</summary>
    public int ReleaseCount { get; private set; }

    /// <summary>True between a completed acquire and the first dispose of its handle.</summary>
    public bool IsHeld { get; private set; }

    /// <summary>The serial passed to the latest <see cref="AcquireAsync" />.</summary>
    public string? LastSerial { get; private set; }

    /// <summary>Runs while an acquire is in progress.</summary>
    public Func<Task>? OnAcquire { get; set; }

    /// <inheritdoc />
    public async Task<IAsyncDisposable> AcquireAsync(string deviceSerial)
    {
        AcquireCount++;
        LastSerial = deviceSerial;
        if (OnAcquire is { } hook)
        {
            await hook().ConfigureAwait(false);
        }

        IsHeld = true;
        Events.Add("acquire");
        return new Handle(this);
    }

    private sealed class Handle(FakeScreenRotationLock owner) : IAsyncDisposable
    {
        private bool _disposed;

        public ValueTask DisposeAsync()
        {
            if (!_disposed)
            {
                _disposed = true;
                owner.IsHeld = false;
                owner.ReleaseCount++;
                owner.Events.Add("release");
            }

            return ValueTask.CompletedTask;
        }
    }
}
