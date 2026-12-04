using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The "Create from gallery" media grid (survey steps 3-4).</summary>
internal sealed class GalleryPickerScreen(UiDriver ui)
{
    private const int MaxScrollAttempts = 3;
    private static readonly UiPoint _scrollStart = new(540, 1800);
    private static readonly UiPoint _scrollEnd = new(540, 700);

    private readonly UiDriver _ui = ui;

    /// <summary>Finds the thumbnail whose content description equals <paramref name="fileName" />
    /// (survey S7: the gallery exposes the transferred file's name as the thumbnail's accessibility
    /// description), scrolling up to 3 times if it is not initially visible.</summary>
    public Task<Result<UiNode>> FindThumbnailAsync(string fileName, CancellationToken cancellationToken) =>
        _ui.ScrollUntilAsync(hierarchy => hierarchy.FindByContentDescription(fileName), MaxScrollAttempts, _scrollStart, _scrollEnd, cancellationToken);

    /// <summary>Taps the clickable ancestor of a found thumbnail node.</summary>
    public Task<Result> TapThumbnailAsync(UiNode thumbnail, CancellationToken cancellationToken) =>
        _ui.TapNodeAsync(thumbnail, cancellationToken);

    /// <summary>Taps "Next" after a thumbnail is selected.</summary>
    public Task<Result> TapNextAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.GalleryNextButton, cancellationToken);
}
