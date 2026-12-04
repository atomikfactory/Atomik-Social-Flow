namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>Options for <see cref="ServiceCollectionExtensions.AddInstagramAndroid" />.</summary>
public sealed class AndroidAutomationOptions
{
    /// <summary>When set, an <c>instagram.selectors.json</c> file in this directory replaces the
    /// embedded catalog entirely (docs/updating-selectors.md). Intended for iterating on selectors
    /// without rebuilding, and logged at Information level when used.</summary>
    public string? SelectorOverrideDirectory { get; set; }

    /// <summary>When Instagram shows "Save draft?" (Start over / Save draft / Keep editing) while
    /// leaving the editor with unsaved edits, tap "Start over" (which discards the draft) instead of
    /// stopping with <c>Automation.DraftPromptShown</c>. Off by default: discarding a draft the user
    /// may care about is destructive.</summary>
    public bool DiscardExistingDraftOnEntry { get; set; }
}
