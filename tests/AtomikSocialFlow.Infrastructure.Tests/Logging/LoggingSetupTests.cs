using AtomikSocialFlow.Infrastructure.Logging;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.Tests.Logging;

public sealed class LoggingSetupTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void CreateLoggerFactory_WritesToRollingFileUnderLogsDirectory()
    {
        var paths = new AppDataPaths(_root);
        var ringBuffer = new RingBufferLogSink();

        using (var factory = LoggingSetup.CreateLoggerFactory(paths, LogEventLevel.Information, ringBuffer))
        {
            var logger = factory.CreateLogger("Test");
            logger.LogInformation("hello from test");
        }

        // Serilog rolls daily on local time, so the expected file name uses the local date (a UTC date fails
        // between local midnight and UTC midnight, e.g. in the evening at UTC-6).
        var expectedFile = Path.Combine(paths.LogsDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");
        File.Exists(expectedFile).ShouldBeTrue();
        File.ReadAllText(expectedFile).ShouldContain("hello from test");
    }

    [Fact]
    public void CreateLoggerFactory_GivenRingBuffer_AlsoReceivesLogLines()
    {
        var paths = new AppDataPaths(_root);
        var ringBuffer = new RingBufferLogSink();

        using (var factory = LoggingSetup.CreateLoggerFactory(paths, LogEventLevel.Information, ringBuffer))
        {
            var logger = factory.CreateLogger("Test");
            logger.LogInformation("visible in ring buffer");
        }

        ringBuffer.GetLines().ShouldContain(line => line.Contains("visible in ring buffer", StringComparison.Ordinal));
    }

    [Fact]
    public void CreateLoggerFactory_BelowMinimumLevel_IsNotWritten()
    {
        var paths = new AppDataPaths(_root);
        var ringBuffer = new RingBufferLogSink();

        using (var factory = LoggingSetup.CreateLoggerFactory(paths, LogEventLevel.Warning, ringBuffer))
        {
            var logger = factory.CreateLogger("Test");
            logger.LogInformation("should not appear");
        }

        ringBuffer.GetLines().ShouldNotContain(line => line.Contains("should not appear", StringComparison.Ordinal));
    }

    // Field bug (docs/diagnostics.md): a run's app-YYYYMMDD.log file can be left held open by a
    // previous session (or briefly scanned by antivirus) at exactly the moment the next run's
    // Serilog file sink tries to open it. Serilog swallows that IOException internally (no SelfLog
    // is wired up) so today the run silently loses ALL file logging while carrying on as if nothing
    // was wrong, including the ring buffer, which is unaffected since it isn't file-backed. This
    // reproduces that by holding the target file open exclusively before building the logger.
    [Fact]
    public void CreateSerilogLogger_PrimaryLogFileLocked_FallsBackToNewFileAndReportsInRingBuffer()
    {
        var paths = new AppDataPaths(_root);
        var ringBuffer = new RingBufferLogSink();
        var primaryPath = Path.Combine(paths.LogsDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");

        using var lockingStream = new FileStream(primaryPath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);

        var serilogLogger = LoggingSetup.CreateSerilogLogger(paths, LogEventLevel.Information, ringBuffer);
        try
        {
            serilogLogger.Information("hello despite a locked primary file");
        }
        finally
        {
            (serilogLogger as IDisposable)?.Dispose();
        }

        var fallbackFiles = Directory.GetFiles(paths.LogsDirectory, "app-fallback-*.log");
        fallbackFiles.ShouldNotBeEmpty();
        File.ReadAllText(fallbackFiles[0]).ShouldContain("hello despite a locked primary file");

        ringBuffer.GetLines().ShouldContain(line =>
            line.Contains("could not be opened", StringComparison.Ordinal) &&
            line.Contains("falling back", StringComparison.Ordinal));
    }

    [Fact]
    public void ResolveMinimumLevel_NoOverride_DefaultsToDebug()
    {
        LoggingSetup.ResolveMinimumLevel(environmentOverride: null).ShouldBe(LogEventLevel.Debug);
    }

    [Fact]
    public void ResolveMinimumLevel_ValidOverride_UsesIt()
    {
        LoggingSetup.ResolveMinimumLevel("Warning").ShouldBe(LogEventLevel.Warning);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-level")]
    public void ResolveMinimumLevel_BlankOrInvalidOverride_FallsBackToDefault(string? environmentOverride)
    {
        LoggingSetup.ResolveMinimumLevel(environmentOverride).ShouldBe(LogEventLevel.Debug);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
