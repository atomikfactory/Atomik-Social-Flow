namespace AtomikSocialFlow.Domain;

/// <summary>Describes an ACTION REQUIRED pause: what the user needs to do, and which
/// <see cref="WorkflowState" /> to resume verification from once they say Continue.</summary>
public sealed record ManualActionRequest(
    ManualActionKind Kind,
    string Title,
    string Instructions,
    string? ExpectedValue,
    WorkflowState ResumeState,
    IReadOnlyList<string>? Candidates = null)
{
    /// <summary>Labels the platform offered when it could not pick automatically (e.g. sound search rows), never null.</summary>
    public IReadOnlyList<string> Candidates { get; init; } = Candidates ?? [];
}
