namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>Options for <see cref="ServiceCollectionExtensions.AddYouTubeAndroid" />.</summary>
public sealed class AndroidAutomationOptions
{
    /// <summary>When set, a <c>youtube.selectors.json</c> file in this directory replaces the
    /// embedded catalog entirely (docs/updating-selectors.md). Intended for iterating on selectors
    /// without rebuilding, and logged at Information level when used.</summary>
    public string? SelectorOverrideDirectory { get; set; }

    /// <summary>When YouTube asks "Continue your draft video?" on entering the creator, tap "Start over"
    /// (which discards the existing draft) instead of stopping with <c>Automation.DraftPromptShown</c>.
    /// Off by default: discarding a draft the user may care about is destructive.</summary>
    public bool DiscardExistingDraftOnEntry { get; set; }
}
