using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>The "Who can view this post" sheet (T12, FR-14): rows Everyone / Friends… / Only you.</summary>
internal sealed class WhoCanViewSheetScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the content-desc-exact "Only you" row.</summary>
    public Task<Result> TapOnlyYouAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.WhoCanViewOnlyYou, cancellationToken);
}
