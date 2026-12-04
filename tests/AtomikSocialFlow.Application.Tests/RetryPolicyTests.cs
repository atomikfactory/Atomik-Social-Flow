using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Application.Tests;

public sealed class RetryPolicyTests
{
    [Fact]
    public async Task ExecuteAsync_TransientErrorThenSuccess_RetriesAndSucceeds()
    {
        var clock = new FakeClock();
        var policy = new RetryPolicy(clock);
        var attempts = 0;

        var result = await policy.ExecuteAsync<int>(
            _ =>
            {
                attempts++;
                return Task.FromResult(attempts < 3
                    ? Result<int>.Failure(new Error("Transient.Busy", "busy"))
                    : Result<int>.Success(42));
            },
            error => error.Code == "Transient.Busy",
            maxAttempts: 5,
            initialDelay: TimeSpan.FromMilliseconds(10),
            CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(42);
        attempts.ShouldBe(3);
        clock.Delays.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ExecuteAsync_NonTransientError_DoesNotRetry()
    {
        var clock = new FakeClock();
        var policy = new RetryPolicy(clock);
        var attempts = 0;

        var result = await policy.ExecuteAsync<int>(
            _ =>
            {
                attempts++;
                return Task.FromResult(Result<int>.Failure(new Error("Permanent.Bad", "bad")));
            },
            error => error.Code == "Transient.Busy",
            maxAttempts: 5,
            initialDelay: TimeSpan.FromMilliseconds(10),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        attempts.ShouldBe(1);
        clock.Delays.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_AlwaysTransient_StopsAtMaxAttempts()
    {
        var clock = new FakeClock();
        var policy = new RetryPolicy(clock);
        var attempts = 0;

        var result = await policy.ExecuteAsync<int>(
            _ =>
            {
                attempts++;
                return Task.FromResult(Result<int>.Failure(new Error("Transient.Busy", "busy")));
            },
            error => error.Code == "Transient.Busy",
            maxAttempts: 3,
            initialDelay: TimeSpan.FromMilliseconds(10),
            CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        attempts.ShouldBe(3);
        clock.Delays.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ExecuteAsync_DelayDoublesEachRetry()
    {
        var clock = new FakeClock();
        var policy = new RetryPolicy(clock);

        await policy.ExecuteAsync<int>(
            _ => Task.FromResult(Result<int>.Failure(new Error("Transient.Busy", "busy"))),
            error => error.Code == "Transient.Busy",
            maxAttempts: 4,
            initialDelay: TimeSpan.FromMilliseconds(10),
            CancellationToken.None);

        clock.Delays.ShouldBe([TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(20), TimeSpan.FromMilliseconds(40)]);
    }
}
