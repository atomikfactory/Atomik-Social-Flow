using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The Shorts camera / creation-mode picker (survey step 2).</summary>
internal sealed class ShortsCameraScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps "Import video from photo library".</summary>
    public Task<Result> TapGalleryButtonAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.CameraGalleryButton, cancellationToken);
}
