namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>Options for <see cref="ServiceCollectionExtensions.AddTikTokAndroid" />.</summary>
public sealed class TikTokAutomationOptions
{
    /// <summary>When set, a <c>tiktok.selectors.json</c> file in this directory replaces the
    /// embedded catalog entirely (docs/updating-selectors.md). Intended for iterating on selectors
    /// without rebuilding, and logged at Information level when used.</summary>
    public string? SelectorOverrideDirectory { get; set; }

    /// <summary>When TikTok cannot be brought back to its <c>Home</c> tab with Back presses (an
    /// interrupted earlier session left the editor or the post page open), force-stop and relaunch
    /// the app instead of stopping with guidance. Off by default: discarding somebody's edits is
    /// destructive. Mirrors YouTube's <c>AndroidAutomationOptions.DiscardExistingDraftOnEntry</c>.</summary>
    public bool DiscardExistingDraftOnEntry { get; set; }
}
