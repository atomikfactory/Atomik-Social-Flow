using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The audio trimmer (docs/plan/09-tiktok-instagram.md I4), opened by tapping the preview
/// bar's "Select track" arrow.</summary>
internal sealed class AudioTrimmerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Reads the selected track's title.</summary>
    public Task<Result<string>> ReadSongTitleAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(InstagramSelectors.AudioSongTitle, cancellationToken);

    /// <summary>Reads the selected track's artist.</summary>
    public Task<Result<string>> ReadTrackArtistAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(InstagramSelectors.AudioTrackArtist, cancellationToken);

    /// <summary>Taps "Done" to add the trimmed audio to the clip and return to the editor.</summary>
    public Task<Result> TapDoneAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.AudioTrimmerDoneButton, cancellationToken);
}
