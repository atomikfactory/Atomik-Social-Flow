using AtomikSocialFlow.Application;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IClock" /> that never really waits: delays complete immediately (after
/// recording how long was requested) and time only advances when the test calls <see cref="Advance" />.</summary>
public sealed class FakeClock : IClock
{
    private readonly List<TimeSpan> _delays = [];

    /// <summary>Creates a fake clock starting at <paramref name="start" />, or 2026-01-01T00:00:00Z by default.</summary>
    public FakeClock(DateTimeOffset? start = null) => UtcNow = start ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <inheritdoc />
    public DateTimeOffset UtcNow { get; private set; }

    /// <summary>Every delay duration requested so far, in call order.</summary>
    public IReadOnlyList<TimeSpan> Delays => _delays;

    /// <summary>Moves <see cref="UtcNow" /> forward by <paramref name="amount" />.</summary>
    public void Advance(TimeSpan amount) => UtcNow += amount;

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _delays.Add(delay);
        UtcNow += delay;
        return Task.CompletedTask;
    }
}
