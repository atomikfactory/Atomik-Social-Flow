namespace AtomikSocialFlow.Domain;

/// <summary>How serious a <see cref="ValidationIssue" /> is.</summary>
public enum ValidationSeverity
{
    /// <summary>Blocks the operation.</summary>
    Error = 0,

    /// <summary>Informational; the operation may proceed after user acknowledgement.</summary>
    Warning = 1,
}
