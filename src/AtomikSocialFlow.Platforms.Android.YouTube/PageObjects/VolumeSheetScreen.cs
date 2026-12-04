using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The volume sheet (survey step 12): reads and sets the "Your audio" and added-music
/// gains. Slider mechanics live in <see cref="YouTubeAudioMixer" />; this page object only handles
/// navigation (Done) and read-back used by <c>VerifyAudioMixAsync</c>.</summary>
internal sealed class VolumeSheetScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps "Done" to return to the editor.</summary>
    public Task<Result> TapDoneAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.VolumeDoneButton, cancellationToken);

    /// <summary>Reads the original-audio and added-music gain labels ("100%", "30%", ...).</summary>
    public async Task<Result<(string OriginalGainText, string MusicGainText)>> ReadGainsAsync(CancellationToken cancellationToken)
    {
        var original = await _ui.ReadTextAsync(YouTubeSelectors.VolumeOriginalTrackGain, cancellationToken).ConfigureAwait(false);
        if (original.IsFailure)
        {
            return Result<(string, string)>.Failure(original.Error);
        }

        var music = await _ui.ReadTextAsync(YouTubeSelectors.VolumeMusicTrackGain, cancellationToken).ConfigureAwait(false);
        if (music.IsFailure)
        {
            return Result<(string, string)>.Failure(music.Error);
        }

        return (original.Value, music.Value);
    }
}
