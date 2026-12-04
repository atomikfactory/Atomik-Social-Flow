using AtomikSocialFlow.Application;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>The real <see cref="IClock" />: wall-clock time and real <see cref="Task.Delay(TimeSpan, CancellationToken)" />.</summary>
public sealed class SystemClock : IClock
{
    /// <inheritdoc />
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.Delay(delay, cancellationToken);
}
