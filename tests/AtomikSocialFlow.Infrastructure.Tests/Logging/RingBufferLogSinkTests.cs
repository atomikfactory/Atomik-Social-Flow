using AtomikSocialFlow.Infrastructure.Logging;
using Serilog;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.Tests.Logging;

public sealed class RingBufferLogSinkTests
{
    private static Serilog.Core.Logger CreateLogger(RingBufferLogSink sink) =>
        new LoggerConfiguration().MinimumLevel.Is(LogEventLevel.Verbose).WriteTo.Sink(sink).CreateLogger();

    [Fact]
    public void GetLines_AfterLogging_ContainsRenderedMessage()
    {
        var sink = new RingBufferLogSink();
        var logger = CreateLogger(sink);

        logger.Information("hello {Name}", "world");

        sink.GetLines().ShouldHaveSingleItem().ShouldContain("hello \"world\"");
    }

    [Fact]
    public void Emit_MoreThanCapacity_KeepsOnlyMostRecentLines()
    {
        var sink = new RingBufferLogSink(capacity: 3);
        var logger = CreateLogger(sink);

        for (var i = 0; i < 5; i++)
        {
            logger.Information("line {Index}", i);
        }

        var lines = sink.GetLines();
        lines.Count.ShouldBe(3);
        lines[0].ShouldContain("line 2");
        lines[1].ShouldContain("line 3");
        lines[2].ShouldContain("line 4");
    }

    [Fact]
    public void Constructor_NonPositiveCapacity_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => new RingBufferLogSink(0));
    }

    [Fact]
    public void GetLines_NoLogsYet_ReturnsEmpty()
    {
        var sink = new RingBufferLogSink();

        sink.GetLines().ShouldBeEmpty();
    }
}
