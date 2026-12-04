using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>Instagram's own "New reel" gallery picker (docs/plan/09-tiktok-instagram.md I11),
/// reached from "Start over". Recognised for recovery only — the share intent (X1) is the
/// automation's actual entry path, so this screen is never picked from directly.</summary>
internal sealed class GalleryPickerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps "Back to Home", leaving the creator entirely.</summary>
    public Task<Result> TapBackToHomeAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.GalleryCancelButton, cancellationToken);
}
