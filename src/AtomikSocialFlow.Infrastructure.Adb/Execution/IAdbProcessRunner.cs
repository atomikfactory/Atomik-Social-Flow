namespace AtomikSocialFlow.Infrastructure.Adb.Execution;

/// <summary>Outcome of one <c>adb.exe</c> invocation. Never thrown; always returned.</summary>
internal readonly record struct ProcessResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    TimeSpan Duration,
    bool TimedOut,
    bool Cancelled)
{
    /// <summary>True when the process ran to completion (not killed) with exit code 0.</summary>
    public bool Succeeded => !TimedOut && !Cancelled && ExitCode == 0;
}

/// <summary>
/// The only type in this project allowed to start <c>adb.exe</c>. Every other component (client,
/// device service, transfer service) goes through this interface, which makes them fully testable
/// with <c>FakeProcessRunner</c> (see AtomikSocialFlow.Testing).
/// </summary>
internal interface IAdbProcessRunner
{
    /// <summary>
    /// Runs <paramref name="adbPath" /> with <paramref name="arguments" /> (passed as a literal argument
    /// list, never a concatenated command line). <paramref name="stdoutSink" />, when supplied, receives
    /// raw stdout bytes (for binary output such as a screenshot); otherwise stdout is captured as UTF-8
    /// text. <paramref name="onStdOutChunk" />, when supplied, is invoked with each decoded text chunk as
    /// it arrives (used for live push progress and for the track-devices frame stream); it is never
    /// invoked when <paramref name="stdoutSink" /> is set. The process (and its whole tree) is killed if
    /// <paramref name="timeout" /> elapses or <paramref name="cancellationToken" /> is triggered.
    /// </summary>
    Task<ProcessResult> RunAsync(
        string adbPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Stream? stdoutSink,
        Action<string>? onStdOutChunk,
        CancellationToken cancellationToken);
}
