namespace AtomikSocialFlow.Domain;

/// <summary>A platform-specific pointer to a catalog track: its native track id and/or a URL.
/// Both are optional extension points for future exact-match selection.</summary>
public sealed record PlatformTrackReference(string? PlatformTrackId, string? Url);
