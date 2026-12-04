using AtomikSocialFlow.Application;

namespace AtomikSocialFlow.Infrastructure;

/// <summary>The real wall clock: <see cref="UtcNow" /> reads <see cref="DateTimeOffset.UtcNow" />
/// and <see cref="DelayAsync" /> really waits via <see cref="Task.Delay(TimeSpan, CancellationToken)" />.</summary>
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}
