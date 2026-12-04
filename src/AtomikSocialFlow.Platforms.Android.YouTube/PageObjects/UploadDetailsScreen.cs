using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The upload details screen (survey steps 14-15, 17). Never resolves the forbidden
/// <c>details.uploadButton</c>/<c>details.saveDraftButton</c> for anything but read-only detection.</summary>
internal sealed class UploadDetailsScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Types <paramref name="title" /> into the caption field, replacing any existing text.</summary>
    public Task<Result> TypeCaptionAsync(string title, CancellationToken cancellationToken) =>
        _ui.TypeIntoAsync(YouTubeSelectors.DetailsCaptionField, title, replaceExisting: true, cancellationToken);

    /// <summary>Reads the caption field back.</summary>
    public Task<Result<string>> ReadCaptionAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(YouTubeSelectors.DetailsCaptionField, cancellationToken);

    /// <summary>Taps "Show more" if it is currently visible; a no-op (success) otherwise.</summary>
    public async Task<Result> TapShowMoreIfPresentAsync(CancellationToken cancellationToken)
    {
        var resolved = await _ui.ResolveAsync(YouTubeSelectors.DetailsShowMore, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return Result.Success();
        }

        return await _ui.TapNodeAsync(resolved.Value.Node, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Taps the "Add description" row (the 3rd not-accessibility-friendly row).</summary>
    public Task<Result> TapAddDescriptionRowAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.DetailsAddDescriptionRow, cancellationToken);

    /// <summary>FR-14: taps the "Visibility" row (the 1st not-accessibility-friendly row) to open the
    /// "Set visibility" picker.</summary>
    public Task<Result> TapVisibilityRowAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.DetailsVisibilityRow, cancellationToken);

    /// <summary>Resolves the (forbidden, never tapped) upload button purely to confirm it is visible.</summary>
    public Task<Result<Selectors.SelectorResolution>> ResolveUploadDetailsButtonAsync(CancellationToken cancellationToken) =>
        _ui.ResolveAsync(YouTubeSelectors.DetailsUploadButton, cancellationToken);

    /// <summary>FR-13: taps "Save draft" (left of "Upload Short"). Only <see cref="YouTubeAndroidAutomation.SaveDraftAsync" />
    /// calls this, and only after the review screen was confirmed.</summary>
    public Task<Result> TapSaveDraftAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.DetailsSaveDraftButton, cancellationToken);
}
