using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>YouTube's Home tab (survey step 1).</summary>
internal sealed class HomeScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the bottom-bar "Create" button.</summary>
    public Task<Result> TapCreateAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.HomeCreateButton, cancellationToken);
}
