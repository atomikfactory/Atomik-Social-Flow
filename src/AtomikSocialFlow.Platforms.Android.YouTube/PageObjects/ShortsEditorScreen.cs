using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The Shorts editor (survey steps 6, 11, 13) — reached both before and after a sound is
/// added, and again after adjusting the volume mix.</summary>
internal sealed class ShortsEditorScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the sound button to open the music picker.</summary>
    public Task<Result> TapSoundButtonAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.EditorAddSoundButton, cancellationToken);

    /// <summary>Taps the volume button to open the volume sheet.</summary>
    public Task<Result> TapVolumeButtonAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.EditorVolumeButton, cancellationToken);

    /// <summary>Taps "Next" to move on to upload details.</summary>
    public Task<Result> TapNextAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.EditorNextButton, cancellationToken);

    /// <summary>Reads the sound button's current title ("Add sound" when none is selected).</summary>
    public Task<Result<string>> ReadSoundButtonTitleAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(YouTubeSelectors.EditorSoundButtonTitle, cancellationToken);
}
