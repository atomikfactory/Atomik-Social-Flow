using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Adb.Execution;

/// <summary>Starts <c>adb.exe</c> via <see cref="ProcessStartInfo.ArgumentList" /> (never a concatenated
/// command line), captures stdout/stderr as UTF-8, and kills the process tree on timeout or cancellation.
/// Never logs command output or file contents; only the argument list, duration and exit code.</summary>
internal sealed class AdbProcessRunner(ILogger<AdbProcessRunner> logger) : IAdbProcessRunner
{
    private readonly ILogger<AdbProcessRunner> _logger = logger;

    /// <inheritdoc />
    public async Task<ProcessResult> RunAsync(
        string adbPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Stream? stdoutSink,
        Action<string>? onStdOutChunk,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(adbPath);
        ArgumentNullException.ThrowIfNull(arguments);

        var startInfo = new ProcessStartInfo(adbPath)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        // CA1873: the joined argument string is a cheap, always-needed debug trace of what was run
        // (never command output or file contents); plain ILogger calls are accepted project-wide.
#pragma warning disable CA1873
        _logger.LogDebug("Running adb {Arguments}", FormatArgumentsForLogging(arguments));
#pragma warning restore CA1873

        using var process = new Process { StartInfo = startInfo };
        var stopwatch = Stopwatch.StartNew();

        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            _logger.LogWarning(ex, "Failed to start '{AdbPath}'.", adbPath);
            return new ProcessResult(-1, string.Empty, ex.Message, stopwatch.Elapsed, TimedOut: false, Cancelled: false);
        }

        // A process with no timeout (adb track-devices) lives as long as the app; the job kills it when the app exits,
        // even when nothing cancels it (a crash, or a window closed before the token fires).
        if (timeout == Timeout.InfiniteTimeSpan)
        {
            KillOnCloseJob.ForAppLifetime.TryAssign(process);
        }

        using var timeoutCts = timeout == Timeout.InfiniteTimeSpan ? new CancellationTokenSource() : new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
        var token = linkedCts.Token;

        var stdOut = new StringBuilder();
        var stdErr = new StringBuilder();
        var stdOutTask = stdoutSink is not null
            ? process.StandardOutput.BaseStream.CopyToAsync(stdoutSink, token)
            : CopyTextAsync(process.StandardOutput, stdOut, onStdOutChunk, token);
        var stdErrTask = CopyTextAsync(process.StandardError, stdErr, onStdOutChunk: null, token);

        var timedOut = false;
        var cancelled = false;
        try
        {
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            await Task.WhenAll(stdOutTask, stdErrTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = timeoutCts.IsCancellationRequested;
            cancelled = !timedOut && cancellationToken.IsCancellationRequested;
            TryKillTree(process);
        }

        stopwatch.Stop();
        var exitCode = timedOut || cancelled ? -1 : SafeExitCode(process);

        if (timedOut)
        {
            _logger.LogWarning("adb command timed out after {Timeout} and was killed.", timeout);
        }
        else if (cancelled)
        {
            _logger.LogWarning("adb command was cancelled and killed.");
        }
        else if (exitCode != 0)
        {
            _logger.LogWarning("adb command exited with code {ExitCode} after {DurationMs} ms.", exitCode, stopwatch.ElapsedMilliseconds);
        }
        else
        {
            // CA1873: ElapsedMilliseconds/exitCode are cheap int reads, not an expensive computation.
#pragma warning disable CA1873
            _logger.LogDebug("adb command completed in {DurationMs} ms with exit code {ExitCode}.", stopwatch.ElapsedMilliseconds, exitCode);
#pragma warning restore CA1873
        }

        return new ProcessResult(exitCode, stdOut.ToString(), stdErr.ToString(), stopwatch.Elapsed, timedOut, cancelled);
    }

    /// <summary>Renders <paramref name="arguments" /> for the "Running adb {Arguments}" debug trace,
    /// redacting the typed chunk of an <c>adb shell input text &lt;chunk&gt;</c> invocation (the only
    /// adb command whose arguments carry what the user typed — a Short's title/description, a music
    /// search query, ...) so raising the file log to Debug by default (docs/diagnostics.md) never
    /// persists it. Every other command's arguments are just app/device identifiers and UI element
    /// coordinates, safe to log as-is.</summary>
    internal static string FormatArgumentsForLogging(IReadOnlyList<string> arguments)
    {
        for (var i = 0; i + 2 < arguments.Count; i++)
        {
            if (string.Equals(arguments[i], "input", StringComparison.Ordinal) &&
                string.Equals(arguments[i + 1], "text", StringComparison.Ordinal))
            {
                return Redact(arguments, i + 2);
            }
        }

        // The clipboard helper's argument is the typed text, base64-encoded.
        for (var i = 0; i + 1 < arguments.Count; i++)
        {
            if (string.Equals(arguments[i], "asf.Clip", StringComparison.Ordinal))
            {
                return Redact(arguments, i + 1);
            }
        }

        return string.Join(' ', arguments);
    }

    private static string Redact(IReadOnlyList<string> arguments, int index)
    {
        var redacted = arguments.ToList();
        redacted[index] = "<redacted>";
        return string.Join(' ', redacted);
    }

    private static int SafeExitCode(Process process)
    {
        try
        {
            return process.ExitCode;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
    }

    private static void TryKillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Already exited between the check and the kill; nothing to do.
        }
        catch (Win32Exception)
        {
            // The process could not be killed (e.g. already terminating); nothing more we can do.
        }
    }

    private static async Task CopyTextAsync(StreamReader reader, StringBuilder accumulator, Action<string>? onStdOutChunk, CancellationToken cancellationToken)
    {
        var buffer = new char[4096];
        while (true)
        {
            var read = await reader.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                return;
            }

            var chunk = new string(buffer, 0, read);
            accumulator.Append(chunk);
            onStdOutChunk?.Invoke(chunk);
        }
    }
}
