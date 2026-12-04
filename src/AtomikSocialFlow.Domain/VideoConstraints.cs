namespace AtomikSocialFlow.Domain;

/// <summary>Platform-specific rules a <c>VideoAsset</c> is validated against.</summary>
public sealed record VideoConstraints(
    IReadOnlyList<string> AllowedContainers,
    TimeSpan MaxDuration,
    long MaxFileSizeBytes,
    int MinShortSide,
    AspectRatio PreferredAspectRatio,
    bool RequireVertical);
