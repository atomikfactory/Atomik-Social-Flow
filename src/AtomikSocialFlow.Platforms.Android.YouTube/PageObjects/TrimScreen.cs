using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The trim screen (survey step 5). A video preview autoplays here, which keeps
/// <c>uiautomator dump</c> from idling (survey S3) until it is paused.</summary>
internal sealed class TrimScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the preview to pause it before further dumps are attempted.</summary>
    public Task<Result> PausePreviewAsync(CancellationToken cancellationToken) =>
        _ui.PausePreviewIfPresentAsync(YouTubeSelectors.TrimPreviewTapTarget, YouTubeSelectors.TrimPlayButton, cancellationToken);

    /// <summary>Taps "Done".</summary>
    public Task<Result> TapDoneAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.TrimDoneButton, cancellationToken);
}
