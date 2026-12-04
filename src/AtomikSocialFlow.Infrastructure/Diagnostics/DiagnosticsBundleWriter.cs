using System.Globalization;
using System.Text;
using System.Text.Json;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Logging;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Diagnostics;

/// <summary>
/// Writes a local diagnostics bundle to <c>diagnostics\&lt;yyyyMMdd-HHmmss&gt;-&lt;Step&gt;\</c> on
/// step failure: <c>screenshot.png</c>, <c>hierarchy.xml</c>, <c>activity.txt</c>,
/// <c>workflow-state.json</c>, <c>adb-log.txt</c>, and <c>summary.md</c>. Every capture is
/// individually tolerant of failure (no device, ADB error, IO error): a partial bundle is written
/// and <see cref="CaptureAsync" /> itself never throws.
/// </summary>
public sealed class DiagnosticsBundleWriter : IDiagnosticsCollector
{
    private static readonly JsonSerializerOptions _workflowStateJsonOptions = new() { WriteIndented = true };

    private readonly AppDataPaths _paths;
    private readonly IAdbClient _adbClient;
    private readonly IClock _clock;
    private readonly IWorkflowStateStore _workflowStateStore;
    private readonly RingBufferLogSink _ringBufferLogSink;
    private readonly ILogger<DiagnosticsBundleWriter> _logger;

    /// <summary>Creates a writer rooted at <paramref name="paths" />'s diagnostics directory.</summary>
    public DiagnosticsBundleWriter(
        AppDataPaths paths,
        IAdbClient adbClient,
        IClock clock,
        IWorkflowStateStore workflowStateStore,
        RingBufferLogSink ringBufferLogSink,
        ILogger<DiagnosticsBundleWriter> logger)
    {
        _paths = paths;
        _adbClient = adbClient;
        _clock = clock;
        _workflowStateStore = workflowStateStore;
        _ringBufferLogSink = ringBufferLogSink;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result<string>> CaptureAsync(DiagnosticsContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

#pragma warning disable CA1031 // This is the last line of defence before a workflow failure is reported;
        // it must never itself throw, whatever an individual capture step does.
        try
        {
            return await CaptureCoreAsync(context, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Diagnostics capture failed unexpectedly for run {RunId}.", context.RunId);
            return new Error("Diagnostics.CaptureFailed", ex.Message);
        }
#pragma warning restore CA1031
    }

    private async Task<Result<string>> CaptureCoreAsync(DiagnosticsContext context, CancellationToken cancellationToken)
    {
        var timestamp = _clock.UtcNow;
        var folderName = string.Create(CultureInfo.InvariantCulture, $"{timestamp:yyyyMMdd-HHmmss}-{context.Step}");
        var folderPath = Path.Combine(_paths.DiagnosticsDirectory, folderName);

        try
        {
            Directory.CreateDirectory(folderPath);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Could not create diagnostics folder {FolderPath}.", folderPath);
            return new Error("Diagnostics.CreateFolderFailed", ex.Message);
        }

        var captures = new List<CaptureOutcome>
        {
            await CaptureScreenshotAsync(context, folderPath, cancellationToken).ConfigureAwait(false),
            await CaptureHierarchyAsync(context, folderPath, cancellationToken).ConfigureAwait(false),
            await CaptureActivityAsync(context, folderPath, cancellationToken).ConfigureAwait(false),
            await CaptureWorkflowStateAsync(context, folderPath, cancellationToken).ConfigureAwait(false),
            CaptureAdbLog(folderPath),
        };

        WriteSummary(context, folderPath, captures, timestamp);

        return Result<string>.Success(folderPath);
    }

    private async Task<CaptureOutcome> CaptureScreenshotAsync(DiagnosticsContext context, string folderPath, CancellationToken cancellationToken)
    {
        const string file = "screenshot.png";
        if (context.DeviceSerial is null)
        {
            return CaptureOutcome.Fail(file, "no device connected");
        }

        try
        {
            var result = await _adbClient.TakeScreenshotAsync(context.DeviceSerial, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                return CaptureOutcome.Fail(file, result.Error.ToString());
            }

            await File.WriteAllBytesAsync(Path.Combine(folderPath, file), result.Value.Png.ToArray(), cancellationToken).ConfigureAwait(false);
            return CaptureOutcome.Ok(file);
        }
        catch (IOException ex)
        {
            return CaptureOutcome.Fail(file, ex.Message);
        }
    }

    private async Task<CaptureOutcome> CaptureHierarchyAsync(DiagnosticsContext context, string folderPath, CancellationToken cancellationToken)
    {
        const string file = "hierarchy.xml";
        if (context.DeviceSerial is null)
        {
            return CaptureOutcome.Fail(file, "no device connected");
        }

        try
        {
            var result = await _adbClient.DumpUiHierarchyAsync(context.DeviceSerial, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                return CaptureOutcome.Fail(file, result.Error.ToString());
            }

            await File.WriteAllTextAsync(Path.Combine(folderPath, file), result.Value.RawXml, cancellationToken).ConfigureAwait(false);
            return CaptureOutcome.Ok(file);
        }
        catch (IOException ex)
        {
            return CaptureOutcome.Fail(file, ex.Message);
        }
    }

    private async Task<CaptureOutcome> CaptureActivityAsync(DiagnosticsContext context, string folderPath, CancellationToken cancellationToken)
    {
        const string file = "activity.txt";
        if (context.DeviceSerial is null)
        {
            return CaptureOutcome.Fail(file, "no device connected");
        }

        try
        {
            var result = await _adbClient.GetCurrentActivityAsync(context.DeviceSerial, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                return CaptureOutcome.Fail(file, result.Error.ToString());
            }

            await File.WriteAllTextAsync(Path.Combine(folderPath, file), result.Value, cancellationToken).ConfigureAwait(false);
            return CaptureOutcome.Ok(file);
        }
        catch (IOException ex)
        {
            return CaptureOutcome.Fail(file, ex.Message);
        }
    }

    private async Task<CaptureOutcome> CaptureWorkflowStateAsync(DiagnosticsContext context, string folderPath, CancellationToken cancellationToken)
    {
        const string file = "workflow-state.json";
        try
        {
            var latest = await _workflowStateStore.LoadLatestAsync(cancellationToken).ConfigureAwait(false);
            var document = new
            {
                context.RunId,
                Step = context.Step.ToString(),
                context.DeviceSerial,
                context.Reason,
                LatestSnapshot = latest.IsSuccess ? latest.Value : null,
            };

            var json = JsonSerializer.Serialize(document, _workflowStateJsonOptions);
            await File.WriteAllTextAsync(Path.Combine(folderPath, file), json, cancellationToken).ConfigureAwait(false);
            return CaptureOutcome.Ok(file);
        }
        catch (IOException ex)
        {
            return CaptureOutcome.Fail(file, ex.Message);
        }
    }

    private CaptureOutcome CaptureAdbLog(string folderPath)
    {
        const string file = "adb-log.txt";
        try
        {
            var lines = _ringBufferLogSink.GetLines();
            File.WriteAllText(Path.Combine(folderPath, file), string.Join(Environment.NewLine, lines));
            return CaptureOutcome.Ok(file);
        }
        catch (IOException ex)
        {
            return CaptureOutcome.Fail(file, ex.Message);
        }
    }

    private static void WriteSummary(DiagnosticsContext context, string folderPath, List<CaptureOutcome> captures, DateTimeOffset timestamp)
    {
        var builder = new StringBuilder();
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"# Diagnostics bundle: {context.Step}"));
        builder.AppendLine();
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"- Run: {context.RunId}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"- Step: {context.Step}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"- Device: {context.DeviceSerial ?? "(none)"}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"- Timestamp (UTC): {timestamp:O}"));
        builder.AppendLine(string.Create(CultureInfo.InvariantCulture, $"- Reason: {context.Reason}"));
        builder.AppendLine();
        builder.AppendLine("## Captures");
        builder.AppendLine();
        foreach (var capture in captures)
        {
            var line = capture.Succeeded
                ? string.Create(CultureInfo.InvariantCulture, $"- [ok] {capture.File}")
                : string.Create(CultureInfo.InvariantCulture, $"- [FAILED] {capture.File}: {capture.FailureReason}");
            builder.AppendLine(line);
        }

        File.WriteAllText(Path.Combine(folderPath, "summary.md"), builder.ToString());
    }

    private sealed record CaptureOutcome(string File, bool Succeeded, string? FailureReason)
    {
        public static CaptureOutcome Ok(string file) => new(file, true, null);

        public static CaptureOutcome Fail(string file, string reason) => new(file, false, reason);
    }
}
