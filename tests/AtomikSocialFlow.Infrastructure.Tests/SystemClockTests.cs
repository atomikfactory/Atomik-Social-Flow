namespace AtomikSocialFlow.Infrastructure.Tests;

public sealed class SystemClockTests
{
    [Fact]
    public void UtcNow_ReturnsCloseToRealUtcNow()
    {
        var clock = new SystemClock();

        var before = DateTimeOffset.UtcNow;
        var value = clock.UtcNow;
        var after = DateTimeOffset.UtcNow;

        value.ShouldBeInRange(before, after);
    }

    [Fact]
    public async Task DelayAsync_ShortDelay_CompletesAfterRequestedTime()
    {
        var clock = new SystemClock();

        var start = DateTimeOffset.UtcNow;
        await clock.DelayAsync(TimeSpan.FromMilliseconds(20), TestContext.Current.CancellationToken);
        var elapsed = DateTimeOffset.UtcNow - start;

        elapsed.ShouldBeGreaterThanOrEqualTo(TimeSpan.FromMilliseconds(10));
    }

    [Fact]
    public async Task DelayAsync_CancelledToken_Throws()
    {
        var clock = new SystemClock();
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => clock.DelayAsync(TimeSpan.FromSeconds(5), cts.Token));
    }
}
