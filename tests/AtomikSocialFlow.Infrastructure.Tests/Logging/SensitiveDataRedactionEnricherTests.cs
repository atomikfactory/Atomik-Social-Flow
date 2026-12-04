using AtomikSocialFlow.Infrastructure.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.Tests.Logging;

public sealed class SensitiveDataRedactionEnricherTests
{
    /// <summary>A minimal in-memory sink that just records every event it receives, for asserting
    /// on properties after enrichment has run.</summary>
    private sealed class RecordingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = [];

        public void Emit(LogEvent logEvent) => Events.Add(logEvent);
    }

    private static (Serilog.Core.Logger Logger, RecordingSink Sink) CreateLogger()
    {
        var sink = new RecordingSink();
        var logger = new LoggerConfiguration()
            .MinimumLevel.Is(LogEventLevel.Verbose)
            .Enrich.With<SensitiveDataRedactionEnricher>()
            .WriteTo.Sink(sink)
            .CreateLogger();
        return (logger, sink);
    }

    [Theory]
    [InlineData("Token")]
    [InlineData("AccessToken")]
    [InlineData("Password")]
    [InlineData("Secret")]
    [InlineData("Authorization")]
    [InlineData("Cookie")]
    [InlineData("apiSECRETkey")]
    public void Enrich_SensitivePropertyName_ValueIsRedacted(string propertyName)
    {
        var (logger, sink) = CreateLogger();

        logger.Information("value is {" + propertyName + "}", "super-secret-value");

        var recordedEvent = sink.Events.ShouldHaveSingleItem();
        var property = recordedEvent.Properties[propertyName];
        (property as ScalarValue)!.Value.ShouldBe("***");
    }

    [Fact]
    public void Enrich_NonSensitivePropertyName_ValueIsUnchanged()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("user {UserName} signed in", "someuser");

        var recordedEvent = sink.Events.ShouldHaveSingleItem();
        var property = recordedEvent.Properties["UserName"];
        (property as ScalarValue)!.Value.ShouldBe("someuser");
    }

    [Fact]
    public void Enrich_MixedProperties_OnlyRedactsSensitiveOnes()
    {
        var (logger, sink) = CreateLogger();

        logger.Information("user {UserName} used token {Token}", "someuser", "abc123");

        var recordedEvent = sink.Events.ShouldHaveSingleItem();
        (recordedEvent.Properties["UserName"] as ScalarValue)!.Value.ShouldBe("someuser");
        (recordedEvent.Properties["Token"] as ScalarValue)!.Value.ShouldBe("***");
    }
}
