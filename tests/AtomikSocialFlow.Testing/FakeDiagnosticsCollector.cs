using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IDiagnosticsCollector" /> that records every capture request instead of
/// writing files, so tests can assert a capture happened (and when) without touching disk.</summary>
public sealed class FakeDiagnosticsCollector : IDiagnosticsCollector
{
    private readonly List<DiagnosticsContext> _captures = [];

    /// <summary>Every context captured so far, in call order.</summary>
    public IReadOnlyList<DiagnosticsContext> Captures => _captures;

    /// <summary>The path returned from <see cref="CaptureAsync" />. Defaults to a fixed fake path.</summary>
    public string BundlePath { get; set; } = "C:\\fake\\diagnostics\\bundle";

    /// <summary>When set, <see cref="CaptureAsync" /> fails with this error instead of succeeding.</summary>
    public Error? FailureToReturn { get; set; }

    /// <summary>Invoked with the context on every capture, after it is recorded and before it returns:
    /// lets a test change the world mid-recovery (e.g. the phone locking between a music step's original
    /// failure and the engine's own re-check before it asks the platform to leave the picker, docs/plan/11).</summary>
    public Action<DiagnosticsContext>? OnCapture { get; set; }

    /// <inheritdoc />
    public Task<Result<string>> CaptureAsync(DiagnosticsContext context, CancellationToken cancellationToken)
    {
        _captures.Add(context);
        OnCapture?.Invoke(context);
        return Task.FromResult(FailureToReturn is { } error ? Result<string>.Failure(error) : Result<string>.Success(BundlePath));
    }
}
