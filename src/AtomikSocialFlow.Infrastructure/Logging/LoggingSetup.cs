using System.Globalization;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Events;
using Serilog.Parsing;

namespace AtomikSocialFlow.Infrastructure.Logging;

/// <summary>Builds the Serilog pipeline shared by the standalone and DI-registered logging setups:
/// a daily-rolling, size-bounded file sink under the app's logs directory (14 files retained), the
/// sensitive-data redaction enricher, and optionally a ring-buffer sink for diagnostics bundles,
/// bridged to <c>Microsoft.Extensions.Logging</c>. Debug by default (docs/diagnostics.md): a field
/// log at Information alone had nothing in it to explain why a workflow step failed, since almost
/// everything the platform automations log is at Debug.</summary>
public static class LoggingSetup
{
    /// <summary>The environment variable that overrides the default minimum log level (e.g.
    /// "Information" to quiet the file log back down, or "Verbose" for more detail than Debug). See
    /// <see cref="ResolveMinimumLevel" /> and docs/configuration.md.</summary>
    public const string LogLevelEnvironmentVariable = "ASF_LOG_LEVEL";

    private const int RetainedFileCount = 14;

    // Debug-level logging (adb command traces, UI-hierarchy waits, ...) is far chattier than
    // Information ever was; bound each file so the 14-file retention above bounds total disk use to
    // roughly 14 * 20 MB = 280 MB in the worst case instead of growing unboundedly within a day.
    private const long FileSizeLimitBytes = 20_000_000;

    private const string OutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {SourceContext}: {Message:lj}{NewLine}{Exception}";

    /// <summary>Creates a standalone <see cref="ILoggerFactory" /> writing to
    /// <paramref name="paths" />'s logs directory at or above <paramref name="minimumLevel" />. A
    /// fresh, unshared <see cref="RingBufferLogSink" /> is used; call the overload taking one
    /// explicitly to share it with a diagnostics collector.</summary>
    public static ILoggerFactory CreateLoggerFactory(AppDataPaths paths, LogEventLevel minimumLevel) =>
        CreateLoggerFactory(paths, minimumLevel, new RingBufferLogSink());

    /// <summary>Creates a standalone <see cref="ILoggerFactory" />, feeding <paramref name="ringBufferSink" />
    /// so a caller (typically a diagnostics collector) can read the recent log lines back.</summary>
    public static ILoggerFactory CreateLoggerFactory(AppDataPaths paths, LogEventLevel minimumLevel, RingBufferLogSink ringBufferSink)
    {
        var logger = CreateSerilogLogger(paths, minimumLevel, ringBufferSink);
        return Microsoft.Extensions.Logging.LoggerFactory.Create(builder => builder.AddSerilog(logger, dispose: true));
    }

    /// <summary>Builds the underlying Serilog logger (used directly by the DI logging
    /// registration so it can register the same <paramref name="ringBufferSink" /> instance in DI).
    /// Resilient by design: Serilog swallows a file sink's open failure internally (nothing is wired
    /// up to <c>Serilog.Debugging.SelfLog</c>), which silently drops every file-logged line for the
    /// rest of the run if today's log file happens to be held open by something else (a previous
    /// session still shutting down, an antivirus scan, ...) at the exact moment this is called. So
    /// before configuring the file sink, this probes whether today's file can actually be opened; if
    /// not, it falls back to a distinctly-named file for this run and records why in
    /// <paramref name="ringBufferSink" /> (and hence in any diagnostics bundle — docs/diagnostics.md)
    /// so the fallback itself is never silent.</summary>
    public static Serilog.ILogger CreateSerilogLogger(AppDataPaths paths, LogEventLevel minimumLevel, RingBufferLogSink ringBufferSink)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(ringBufferSink);

        var logFilePath = ResolveWritableLogFilePath(paths.LogsDirectory, ringBufferSink);

        return new LoggerConfiguration()
            .MinimumLevel.Is(minimumLevel)
            .Enrich.With<SensitiveDataRedactionEnricher>()
            .Enrich.FromLogContext()
            .WriteTo.File(
                logFilePath,
                formatProvider: CultureInfo.InvariantCulture,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: RetainedFileCount,
                fileSizeLimitBytes: FileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                outputTemplate: OutputTemplate)
            .WriteTo.Sink(ringBufferSink)
            .CreateLogger();
    }

    /// <summary>Resolves the minimum level the file and ring-buffer sinks run at: <paramref name="defaultLevel" />
    /// (<see cref="LogEventLevel.Debug" /> everywhere this is called in production) unless
    /// <see cref="LogLevelEnvironmentVariable" /> names a recognized <see cref="LogEventLevel" />
    /// (e.g. "Information" to shrink the file log back down, case-insensitive). An unset, blank, or
    /// unrecognized value falls back to <paramref name="defaultLevel" /> silently — there is no
    /// logger yet at this point in startup to report a bad value to.</summary>
    public static LogEventLevel ResolveMinimumLevel(string? environmentOverride, LogEventLevel defaultLevel = LogEventLevel.Debug) =>
        !string.IsNullOrWhiteSpace(environmentOverride) &&
        Enum.TryParse<LogEventLevel>(environmentOverride, ignoreCase: true, out var parsed)
            ? parsed
            : defaultLevel;

    /// <summary>Returns the Serilog rolling-file template (<c>app-.log</c>, i.e. "app-YYYYMMDD.log")
    /// when today's concrete file can actually be opened for append right now, or a fallback template
    /// carrying its own run-unique timestamp (so nothing else could possibly be holding it open) when
    /// it can't — reporting the fallback to <paramref name="ringBufferSink" /> either way it happens.</summary>
    private static string ResolveWritableLogFilePath(string logsDirectory, RingBufferLogSink ringBufferSink)
    {
        var primaryFile = Path.Combine(logsDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");
        if (TryProbeOpenForAppend(primaryFile, out var probeError))
        {
            return Path.Combine(logsDirectory, "app-.log");
        }

        var fallbackTemplate = Path.Combine(logsDirectory, $"app-fallback-{DateTime.Now:yyyyMMdd-HHmmssfff}-.log");
        EmitFallbackNotice(ringBufferSink, primaryFile, fallbackTemplate, probeError!);
        return fallbackTemplate;
    }

    private static bool TryProbeOpenForAppend(string path, out string? error)
    {
        try
        {
            using var probe = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Writes a fallback notice straight to <paramref name="ringBufferSink" />, bypassing the
    /// minimum-level filtering of the logger being built (there is no logger yet) so this can never
    /// itself be silently dropped. Built from a fixed <see cref="TextToken" /> rather than a parsed
    /// message template so the file paths in it are rendered verbatim, not interpreted as property
    /// placeholders.</summary>
    private static void EmitFallbackNotice(RingBufferLogSink ringBufferSink, string primaryFile, string fallbackTemplate, string reason)
    {
        var message =
            $"Primary log file \"{primaryFile}\" could not be opened ({reason}); falling back to \"{fallbackTemplate}\" for this run.";
        var template = new MessageTemplate(message, [new TextToken(message)]);
        ringBufferSink.Emit(new LogEvent(DateTimeOffset.Now, LogEventLevel.Warning, exception: null, template, []));
    }
}
