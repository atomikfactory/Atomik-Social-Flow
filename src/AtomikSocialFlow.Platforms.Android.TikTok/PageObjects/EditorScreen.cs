using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>TikTok's editor (T3, T8): reached directly from the share intent, before and after a
/// sound is added.</summary>
internal sealed class EditorScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the <c>tv_top_text</c> row ("Add sound", or the current sound's title) to open
    /// the sound sheet. <see cref="UiDriver.TapAsync" /> resolves the text node and walks up to its
    /// clickable ancestor.</summary>
    public Task<Result> TapSoundButtonAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.EditorSoundButton, cancellationToken);

    /// <summary>Reads the sound button's current title ("Add sound" when none is selected, T8).</summary>
    public Task<Result<string>> ReadSoundButtonTitleAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(TikTokSelectors.EditorSoundButton, cancellationToken);

    /// <summary>Taps "Next" (NOT "Your Story") to move on to the post page.</summary>
    public Task<Result> TapNextAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.EditorNextButton, cancellationToken);
}
