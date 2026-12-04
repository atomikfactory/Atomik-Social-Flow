namespace AtomikSocialFlow.Domain;

/// <summary>A workflow failure: a machine-readable code, message, the step it occurred at, and an
/// optional path to a captured diagnostics bundle.</summary>
public sealed record WorkflowError(string Code, string Message, WorkflowState Step, string? DiagnosticsPath);
