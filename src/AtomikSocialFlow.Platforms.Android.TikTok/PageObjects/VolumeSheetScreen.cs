using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>The volume sheet (T7): "Done", "Original" + a <c>SeekBar</c>, "Sound" + a <c>SeekBar</c>.
/// Slider mechanics live in <see cref="TikTokAudioMixer" />; this page object only handles navigation.</summary>
internal sealed class VolumeSheetScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps "Done" to return to the sound sheet.</summary>
    public Task<Result> TapDoneAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.VolumeDoneButton, cancellationToken);
}
