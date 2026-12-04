namespace AtomikSocialFlow.Domain;

/// <summary>A single validation finding: a machine-readable code, a human-readable message, and its severity.</summary>
public sealed record ValidationIssue(string Code, string Message, ValidationSeverity Severity);
