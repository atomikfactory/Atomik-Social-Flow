using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The "New reel" share screen (docs/plan/09-tiktok-instagram.md I10), the review screen:
/// <c>share_button</c> is resolved read-only to confirm it is visible, never tapped.</summary>
internal sealed class ShareScreenScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Dismisses the one-time "Others can now download and share your reels" sheet (X5)
    /// if it is currently showing (its <c>layout_container_bottom_sheet</c> overlays the share
    /// screen the first time it is reached); a no-op otherwise. Never taps "Manage settings".</summary>
    public async Task<Result> DismissDownloadPrivacyNuxIfPresentAsync(CancellationToken cancellationToken)
    {
        var resolved = await _ui.ResolveAsync(InstagramSelectors.ShareNuxContinueButton, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return Result.Success();
        }

        return await _ui.TapNodeAsync(resolved.Value.Node, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Types <paramref name="caption" /> into the caption field, replacing any existing text.</summary>
    public Task<Result> TypeCaptionAsync(string caption, CancellationToken cancellationToken) =>
        _ui.TypeIntoAsync(InstagramSelectors.ShareCaptionInputTextView, caption, replaceExisting: true, cancellationToken);

    /// <summary>Reads the caption field back.</summary>
    public Task<Result<string>> ReadCaptionAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(InstagramSelectors.ShareCaptionInputTextView, cancellationToken);

    /// <summary>Leaves in-place caption editing with the action bar's "OK" when it is showing (Back only hides the
    /// keyboard, which comes straight back; Pixel 11 Pro, 448.0.0.52.84), falling back to hiding the keyboard. A caption
    /// ending in a hashtag first gets a space, or the open suggestion dropdown swallows the tap on "OK"; "OK" is tapped
    /// once more if caption editing is still showing afterwards.</summary>
    public async Task<Result> ConfirmCaptionAsync(string caption, CancellationToken cancellationToken)
    {
        var closeSuggestions = await _ui.CloseTagSuggestionsAsync(caption, cancellationToken).ConfigureAwait(false);
        if (closeSuggestions.IsFailure)
        {
            return closeSuggestions;
        }

        for (var attempt = 0; attempt < MaxCaptionConfirmTaps; attempt++)
        {
            var ok = await _ui.ResolveAsync(InstagramSelectors.ShareCaptionDoneButton, cancellationToken).ConfigureAwait(false);
            if (ok.IsFailure)
            {
                return attempt == 0 ? await _ui.HideKeyboardIfShownAsync(cancellationToken).ConfigureAwait(false) : Result.Success();
            }

            var tap = await _ui.TapNodeAsync(ok.Value.Node, cancellationToken).ConfigureAwait(false);
            if (tap.IsFailure)
            {
                return tap;
            }
        }

        var stillEditing = await _ui.ResolveAsync(InstagramSelectors.ShareCaptionDoneButton, cancellationToken).ConfigureAwait(false);
        return stillEditing.IsSuccess
            ? new Error(AutomationErrorCodes.ScreenNotReached, "Instagram stayed in caption editing after tapping OK twice.")
            : Result.Success();
    }

    private const int MaxCaptionConfirmTaps = 2;

    /// <summary>Scrolls the share screen until the "Audience" row is visible (it sits below the fold), then taps it.
    /// Swipes run inside the scroll view, away from its edges; a swipe never taps a row.</summary>
    public async Task<Result> OpenAudienceAsync(CancellationToken cancellationToken)
    {
        for (var swipe = 0; ; swipe++)
        {
            var row = await _ui.ResolveAsync(InstagramSelectors.ShareAudienceRow, cancellationToken).ConfigureAwait(false);
            if (row.IsSuccess)
            {
                return await _ui.TapNodeAsync(row.Value.Node, cancellationToken).ConfigureAwait(false);
            }

            if (swipe >= MaxAudienceScrolls)
            {
                return row.ToResult();
            }

            var scroll = await _ui.ResolveAsync(InstagramSelectors.ShareScrollContainer, cancellationToken).ConfigureAwait(false);
            if (scroll.IsFailure)
            {
                return scroll.ToResult();
            }

            var area = scroll.Value.Node.Bounds;
            var x = area.Center.X;
            var drag = await _ui.DragAsync(
                new UiPoint(x, area.Bottom - (area.Height / 6)), new UiPoint(x, area.Top + (area.Height / 3)), TimeSpan.FromMilliseconds(400), cancellationToken)
                .ConfigureAwait(false);
            if (drag.IsFailure)
            {
                return drag;
            }
        }
    }

    /// <summary>Reads the "Audience" row's value ("Everyone" / "Close Friends").</summary>
    public Task<Result<string>> ReadAudienceAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(InstagramSelectors.ShareAudienceValue, cancellationToken);

    private const int MaxAudienceScrolls = 3;

    /// <summary>Resolves the (forbidden, never tapped) share/"Next" button purely to confirm it is visible.</summary>
    public Task<Result<Selectors.SelectorResolution>> ResolveShareButtonAsync(CancellationToken cancellationToken) =>
        _ui.ResolveAsync(InstagramSelectors.ShareShareButton, cancellationToken);

    /// <summary>FR-13: taps "Save draft" (left of the "Next"/share control). Only
    /// <see cref="InstagramAndroidAutomation.SaveDraftAsync" /> calls this, and only after the review
    /// screen was confirmed.</summary>
    public Task<Result> TapSaveDraftAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.ShareSaveDraftButton, cancellationToken);
}
