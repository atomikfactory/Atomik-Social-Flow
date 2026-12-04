using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Presentation;

/// <summary>Platform-specific display strings used across the Prepare page and the workflow's step
/// labels (docs/plan/09-tiktok-instagram.md §5): kept in one place so a new platform only needs one
/// switch updated here, never scattered string literals. Falls back to the enum's own name for
/// anything not listed, which never happens for the three platforms this app targets.</summary>
public static class PlatformDisplay
{
    /// <summary>The platform's display name ("YouTube", "Instagram", "TikTok").</summary>
    public static string Name(Platform platform) => platform switch
    {
        Platform.YouTube => "YouTube",
        Platform.Instagram => "Instagram",
        Platform.TikTok => "TikTok",
        _ => platform.ToString(),
    };

    /// <summary>The short-form noun for this platform's clip ("Short", "Reel", "TikTok").</summary>
    public static string ShortFormNoun(Platform platform) => platform switch
    {
        Platform.YouTube => "Short",
        Platform.Instagram => "Reel",
        Platform.TikTok => "TikTok",
        _ => "video",
    };

    /// <summary>The name of the platform's in-app creator/editor ("Shorts creator", "Reels editor", "editor").</summary>
    public static string CreatorName(Platform platform) => platform switch
    {
        Platform.YouTube => "Shorts creator",
        Platform.Instagram => "Reels editor",
        Platform.TikTok => "editor",
        _ => "creator",
    };
}
