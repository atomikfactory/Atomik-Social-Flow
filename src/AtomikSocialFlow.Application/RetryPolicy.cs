using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Retries a fallible operation with exponential backoff, delaying through <see cref="IClock" />
/// so tests run instantly.</summary>
public sealed class RetryPolicy(IClock clock)
{
    private readonly IClock _clock = clock;

    /// <summary>Runs <paramref name="operation" />, retrying up to <paramref name="maxAttempts" /> times
    /// (with the delay doubling from <paramref name="initialDelay" /> each retry) while its error
    /// satisfies <paramref name="isTransient" />. Returns the first success or the last failure.</summary>
    public async Task<Result<T>> ExecuteAsync<T>(
        Func<CancellationToken, Task<Result<T>>> operation,
        Func<Error, bool> isTransient,
        int maxAttempts,
        TimeSpan initialDelay,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(isTransient);
        if (maxAttempts < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(maxAttempts), maxAttempts, "At least one attempt is required.");
        }

        var delay = initialDelay;
        for (var attempt = 1; ; attempt++)
        {
            var result = await operation(cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess || attempt >= maxAttempts || !isTransient(result.Error))
            {
                return result;
            }

            await _clock.DelayAsync(delay, cancellationToken).ConfigureAwait(false);
            delay += delay;
        }
    }
}
