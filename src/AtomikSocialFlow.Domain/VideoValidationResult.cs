namespace AtomikSocialFlow.Domain;

/// <summary>The outcome of validating a <see cref="VideoAsset" /> against <see cref="VideoConstraints" />.
/// <see cref="IsValid" /> is true when <see cref="Errors" /> is empty, regardless of warnings.</summary>
public sealed record VideoValidationResult(bool IsValid, IReadOnlyList<ValidationIssue> Errors, IReadOnlyList<ValidationIssue> Warnings);
