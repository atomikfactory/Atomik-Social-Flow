using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>
/// Applies an <see cref="AudioMix" /> through YouTube's volume sheet (survey S9): each track row
/// exposes a <c>track_gain</c> label ("100%") and a <c>slider</c> <c>SeekBar</c>; tapping the slider
/// at a horizontal fraction sets that exact percentage. Assumes the volume sheet is already open
/// (<see cref="IAudioMixer.ApplyAsync" />'s contract).
/// </summary>
public sealed class YouTubeAudioMixer : IAudioMixer
{
    private const int MaxCorrectionAttempts = 3;

    /// <inheritdoc />
    public async Task<Result<AudioMixOutcome>> ApplyAsync(UiDriver ui, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(mix);

        var original = await ApplyTrackAsync(
            ui, YouTubeSelectors.VolumeOriginalTrackGain, YouTubeSelectors.VolumeOriginalSlider, mix.OriginalVolume.Value, cancellationToken)
            .ConfigureAwait(false);
        if (original.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(original.Error);
        }

        var music = await ApplyTrackAsync(
            ui, YouTubeSelectors.VolumeMusicTrackGain, YouTubeSelectors.VolumeMusicSlider, mix.AddedMusicVolume.Value, cancellationToken)
            .ConfigureAwait(false);
        if (music.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(music.Error);
        }

        var observedMix = new AudioMix(new Percentage(original.Value), new Percentage(music.Value));
        if (original.Value == mix.OriginalVolume.Value && music.Value == mix.AddedMusicVolume.Value)
        {
            return Result<AudioMixOutcome>.Success(new AudioMixOutcome.Applied(observedMix));
        }

        return Result<AudioMixOutcome>.Success(new AudioMixOutcome.Unverified(
            $"Sliders read {original.Value}%/{music.Value}% after {MaxCorrectionAttempts} attempts; requested "
                + $"{mix.OriginalVolume.Value}%/{mix.AddedMusicVolume.Value}%.",
            observedMix));
    }

    private static async Task<Result<int>> ApplyTrackAsync(
        UiDriver ui, string gainSelector, string sliderSelector, int target, CancellationToken cancellationToken)
    {
        var initialGain = await ui.ResolveAsync(gainSelector, cancellationToken).ConfigureAwait(false);
        if (initialGain.IsFailure)
        {
            return Result<int>.Failure(initialGain.Error);
        }

        var observed = ParsePercent(initialGain.Value.Node.Text);
        var fraction = target / 100.0;

        for (var attempt = 1; attempt <= MaxCorrectionAttempts && observed != target; attempt++)
        {
            var slider = await ui.ResolveAsync(sliderSelector, cancellationToken).ConfigureAwait(false);
            if (slider.IsFailure)
            {
                return Result<int>.Failure(slider.Error);
            }

            var tap = await ui.SetSliderFractionAsync(slider.Value.Node, fraction, cancellationToken).ConfigureAwait(false);
            if (tap.IsFailure)
            {
                return Result<int>.Failure(tap.Error);
            }

            var reread = await ui.ResolveAsync(gainSelector, cancellationToken).ConfigureAwait(false);
            if (reread.IsFailure)
            {
                return Result<int>.Failure(reread.Error);
            }

            observed = ParsePercent(reread.Value.Node.Text);

            // Linear correction: the last tap's residual error tells us how far off the fraction mapping
            // was, so nudge it proportionally rather than retrying the same fraction.
            var residual = target - observed;
            fraction = Math.Clamp(fraction + (residual / 100.0), 0.0, 1.0);
        }

        return observed;
    }

    private static int ParsePercent(string text) => int.Parse(text.TrimEnd('%'), CultureInfo.InvariantCulture);
}
