using AtomikSocialFlow.Infrastructure.Adb.Execution;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IAdbProcessRunner" /> that never starts a real process. Responses are scripted
/// by matching a prefix of the argument list (e.g. <c>["-s", "SERIAL", "shell", "getprop"]</c>); the
/// first script registered whose prefix matches wins. Every invocation is recorded for assertions.</summary>
public sealed class FakeProcessRunner : IAdbProcessRunner
{
    private readonly List<(Func<IReadOnlyList<string>, bool> Matches, ScriptedResponse Response)> _scripts = [];

    /// <summary>Every call made so far, in call order.</summary>
    public List<Invocation> Invocations { get; } = [];

    /// <summary>Returned when no script matches an invocation.</summary>
    public ScriptedResponse DefaultResponse { get; set; } = new();

    /// <summary>Scripts a response for any invocation whose leading arguments equal <paramref name="argumentPrefix" />.</summary>
    public void When(IReadOnlyList<string> argumentPrefix, ScriptedResponse response) =>
        _scripts.Add((args => MatchesPrefix(args, argumentPrefix), response));

    /// <summary>Scripts a response chosen by an arbitrary predicate over the full argument list.</summary>
    public void When(Func<IReadOnlyList<string>, bool> predicate, ScriptedResponse response) =>
        _scripts.Add((predicate, response));

    /// <inheritdoc />
    // Explicit implementation: ProcessResult/IAdbProcessRunner are internal to AtomikSocialFlow.Infrastructure.Adb
    // (exposed here only via InternalsVisibleTo); a public member cannot return a type that is not
    // itself public (CS0050), so this is reached only through an IAdbProcessRunner-typed reference.
    async Task<ProcessResult> IAdbProcessRunner.RunAsync(
        string adbPath,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        Stream? stdoutSink,
        Action<string>? onStdOutChunk,
        CancellationToken cancellationToken)
    {
        Invocations.Add(new Invocation(adbPath, arguments, timeout));
        var response = FindResponse(arguments);

        if (response.Chunks is { } chunks)
        {
            foreach (var chunk in chunks)
            {
                cancellationToken.ThrowIfCancellationRequested();
                onStdOutChunk?.Invoke(chunk);
            }
        }

        if (response.BinaryStdOut is { } bytes && stdoutSink is not null)
        {
            await stdoutSink.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
        }

        if (response.Hang)
        {
            using var timeoutCts = timeout == Timeout.InfiniteTimeSpan ? new CancellationTokenSource() : new CancellationTokenSource(timeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, linkedCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                var timedOut = timeoutCts.IsCancellationRequested;
                var cancelled = !timedOut && cancellationToken.IsCancellationRequested;
                return new ProcessResult(-1, response.StdOut, response.StdErr, response.Delay, timedOut, cancelled);
            }
        }

        if (response.Delay > TimeSpan.Zero)
        {
            await Task.Delay(response.Delay, cancellationToken).ConfigureAwait(false);
        }

        return new ProcessResult(response.ExitCode, response.StdOut, response.StdErr, response.Delay, TimedOut: false, Cancelled: false);
    }

    private ScriptedResponse FindResponse(IReadOnlyList<string> arguments)
    {
        foreach (var (matches, response) in _scripts)
        {
            if (matches(arguments))
            {
                return response;
            }
        }

        return DefaultResponse;
    }

    private static bool MatchesPrefix(IReadOnlyList<string> arguments, IReadOnlyList<string> prefix)
    {
        if (arguments.Count < prefix.Count)
        {
            return false;
        }

        for (var i = 0; i < prefix.Count; i++)
        {
            if (!string.Equals(arguments[i], prefix[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>One recorded call to <see cref="IAdbProcessRunner.RunAsync" />.</summary>
    public sealed record Invocation(string AdbPath, IReadOnlyList<string> Arguments, TimeSpan Timeout);

    /// <summary>A scripted outcome for a matched invocation.</summary>
    public sealed class ScriptedResponse
    {
        /// <summary>Captured stdout text returned in the result.</summary>
        public string StdOut { get; init; } = string.Empty;

        /// <summary>Captured stderr text returned in the result.</summary>
        public string StdErr { get; init; } = string.Empty;

        /// <summary>Process exit code.</summary>
        public int ExitCode { get; init; }

        /// <summary>Simulated processing delay before returning (honours cancellation).</summary>
        public TimeSpan Delay { get; init; }

        /// <summary>When true, the call blocks until the timeout elapses or the token is cancelled,
        /// simulating a process that never exits (for timeout/cancellation tests).</summary>
        public bool Hang { get; init; }

        /// <summary>Text chunks delivered to the caller's <c>onStdOutChunk</c> callback, in order, before
        /// the response completes (used for push-progress and track-devices streaming tests).</summary>
        public IReadOnlyList<string>? Chunks { get; init; }

        /// <summary>Bytes written to the caller's binary sink, when one was supplied.</summary>
        public byte[]? BinaryStdOut { get; init; }
    }
}
