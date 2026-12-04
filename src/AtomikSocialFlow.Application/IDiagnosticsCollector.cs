using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>What a diagnostics capture is about: which run, which step, which device (if any),
/// and why it was triggered.</summary>
public sealed record DiagnosticsContext(Guid RunId, WorkflowState Step, string? DeviceSerial, string Reason);

/// <summary>Captures a local diagnostics bundle (screenshot, UI hierarchy, activity, ADB log,
/// workflow state, summary) on step failure, before the workflow reports <c>Failed</c>.</summary>
public interface IDiagnosticsCollector
{
    /// <summary>Captures a diagnostics bundle for <paramref name="context" />, returning its folder path.</summary>
    Task<Result<string>> CaptureAsync(DiagnosticsContext context, CancellationToken cancellationToken);
}
