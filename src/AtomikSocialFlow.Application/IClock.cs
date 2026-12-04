namespace AtomikSocialFlow.Application;

/// <summary>An abstraction over wall-clock time and delays, so retry/backoff logic is instant in tests.</summary>
public interface IClock
{
    /// <summary>The current UTC time.</summary>
    DateTimeOffset UtcNow { get; }

    /// <summary>Asynchronously waits for <paramref name="delay" />. A fake implementation completes immediately.</summary>
    Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken);
}
