using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The full-screen description editor (survey step 16).</summary>
internal sealed class DescriptionEditorScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Types <paramref name="description" />, replacing any existing text.</summary>
    public Task<Result> TypeDescriptionAsync(string description, CancellationToken cancellationToken) =>
        _ui.TypeIntoAsync(YouTubeSelectors.DescriptionEditText, description, replaceExisting: true, cancellationToken);

    /// <summary>Taps "Back" to return to the upload details screen.</summary>
    public Task<Result> TapBackAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.DescriptionBack, cancellationToken);
}
