namespace AtomikSocialFlow.Presentation;

/// <summary>One flattened row of a UI hierarchy dump, shown in the diagnostics page's element list
/// (AC-X1).</summary>
public sealed record ElementRow(
    string ClassName,
    string ResourceId,
    string Text,
    string ContentDescription,
    string Bounds,
    bool Clickable);
