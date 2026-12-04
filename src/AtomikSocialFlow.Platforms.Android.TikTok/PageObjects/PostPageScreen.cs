using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>The post page (T9, T12). Never resolves the forbidden <c>post.postButton</c> for
/// anything but read-only detection; <c>post.draftsButton</c> is tapped only by
/// <see cref="TikTokAndroidAutomation.SaveDraftAsync" />.</summary>
internal sealed class PostPageScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Types <paramref name="caption" /> into the description field, replacing any existing text.</summary>
    public Task<Result> TypeCaptionAsync(string caption, CancellationToken cancellationToken) =>
        _ui.TypeIntoAsync(TikTokSelectors.CaptionField, caption, replaceExisting: true, cancellationToken);

    /// <summary>When <paramref name="caption" /> ends in a hashtag or mention, types one space so TikTok closes the
    /// suggestion list it opens over the whole post page (a tap anywhere below the caption would otherwise pick a
    /// suggestion and rewrite the tag; Pixel 11 Pro, 2026-09-23). The caption field must still have focus.</summary>
    public Task<Result> CloseTagSuggestionsAsync(string caption, CancellationToken cancellationToken) =>
        _ui.CloseTagSuggestionsAsync(caption, cancellationToken);

    /// <summary>Reads the description field back.</summary>
    public Task<Result<string>> ReadCaptionAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(TikTokSelectors.CaptionField, cancellationToken);

    /// <summary>Taps the row reading "&lt;audience&gt; can view this post" to open
    /// <c>WhoCanViewSheet</c>.</summary>
    public Task<Result> TapVisibilityRowAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.VisibilityRow, cancellationToken);

    /// <summary>Reads the visibility row's content description verbatim (e.g. "Everyone can view this
    /// post", "Only you can view this post") — the row carries the audience state only in its
    /// description, not in a separate readable text field.</summary>
    public async Task<Result<string>> ReadVisibilityDescriptionAsync(CancellationToken cancellationToken)
    {
        var resolved = await _ui.ResolveAsync(TikTokSelectors.VisibilityRow, cancellationToken).ConfigureAwait(false);
        return resolved.IsFailure ? Result<string>.Failure(resolved.Error) : resolved.Value.Node.ContentDescription;
    }

    /// <summary>Resolves the (forbidden, never tapped) Post button purely to confirm it is visible.</summary>
    public Task<Result<SelectorResolution>> ResolvePostButtonAsync(CancellationToken cancellationToken) =>
        _ui.ResolveAsync(TikTokSelectors.PostButton, cancellationToken);

    /// <summary>FR-13: taps "Drafts" (to the left of "Post"). Only
    /// <see cref="TikTokAndroidAutomation.SaveDraftAsync" /> calls this, and only after the review
    /// screen was confirmed.</summary>
    public Task<Result> TapDraftsAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.DraftsButton, cancellationToken);
}
