using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>
/// Applies an <see cref="AudioMix" /> through TikTok's volume sheet (T7): the "Original" and "Sound"
/// <c>SeekBar</c>s are set by tapping the *drawn track*'s fraction (docs/plan/10 field bug: tapping the
/// raw <c>SeekBar</c> bounds' fraction both misses the target -- the track is inset from the bounds by
/// the widget's own padding -- and, at fraction 1.0, lands one pixel off the right edge of the screen,
/// where the tap is silently dropped), then read back with a screenshot pixel scan
/// (<see cref="TikTokSliderPixelScanner" />) since neither slider exposes a value in the accessibility
/// tree. Assumes the volume sheet is already open (<see cref="IAudioMixer.ApplyAsync" />'s contract).
/// </summary>
public sealed class TikTokAudioMixer : IAudioMixer
{
    private const int ToleranceInPercent = 3;

    /// <summary>Gives the SeekBar's thumb-slide animation time to settle before a screenshot reads its
    /// position -- reading immediately after a tap risked catching the thumb mid-animation. Applied
    /// through <see cref="UiDriver.Clock" />, so tests stay instant.</summary>
    private static readonly TimeSpan _settleDelay = TimeSpan.FromMilliseconds(300);

    /// <inheritdoc />
    public async Task<Result<AudioMixOutcome>> ApplyAsync(UiDriver ui, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(mix);

        var original = await SetAndReadBackAsync(ui, TikTokSelectors.VolumeOriginalSlider, mix.OriginalVolume.Value, cancellationToken)
            .ConfigureAwait(false);
        if (original.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(original.Error);
        }

        var music = await SetAndReadBackAsync(ui, TikTokSelectors.VolumeMusicSlider, mix.AddedMusicVolume.Value, cancellationToken)
            .ConfigureAwait(false);
        if (music.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(music.Error);
        }

        if (original.Value is not { } observedOriginal || music.Value is not { } observedMusic)
        {
            return Result<AudioMixOutcome>.Success(new AudioMixOutcome.Unverified(
                "Could not read the slider thumb positions back from a screenshot (TikTok exposes no value in the accessibility tree; T7).",
                PartialObservedMix(original.Value, music.Value)));
        }

        var observedMix = new AudioMix(new Percentage(observedOriginal), new Percentage(observedMusic));
        var withinTolerance =
            Math.Abs(observedOriginal - mix.OriginalVolume.Value) <= ToleranceInPercent
            && Math.Abs(observedMusic - mix.AddedMusicVolume.Value) <= ToleranceInPercent;

        return withinTolerance
            ? Result<AudioMixOutcome>.Success(new AudioMixOutcome.Applied(observedMix))
            : Result<AudioMixOutcome>.Success(new AudioMixOutcome.Unverified(
                $"Slider scan read {observedOriginal}%/{observedMusic}%; requested "
                    + $"{mix.OriginalVolume.Value}%/{mix.AddedMusicVolume.Value}%.",
                observedMix));
    }

    /// <summary>Taps <paramref name="sliderSelectorName" />'s drawn track at <paramref name="targetPercent" />'s
    /// fraction, then reads the slider back via <see cref="ReadBackAsync" />.</summary>
    private static async Task<Result<int?>> SetAndReadBackAsync(
        UiDriver ui, string sliderSelectorName, int targetPercent, CancellationToken cancellationToken)
    {
        var slider = await ui.ResolveAsync(sliderSelectorName, cancellationToken).ConfigureAwait(false);
        if (slider.IsFailure)
        {
            return Result<int?>.Failure(slider.Error);
        }

        var tap = await TapDrawnTrackFractionAsync(ui, slider.Value.Node.Bounds, targetPercent / 100.0, cancellationToken)
            .ConfigureAwait(false);
        if (tap.IsFailure)
        {
            return Result<int?>.Failure(tap.Error);
        }

        return await ReadBackAsync(ui, sliderSelectorName, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Taps <paramref name="bounds" />'s *drawn track* at <paramref name="fraction" /> of its
    /// width, rather than <paramref name="bounds" /> itself: scans a fresh screenshot for the track's
    /// real extents (<see cref="TikTokSliderPixelScanner.TryScanTrackExtents" />) so the tap lands where
    /// Android's <c>AbsSeekBar</c> actually maps it to a value -- the track is inset from
    /// <paramref name="bounds" /> by the widget's own padding (T7/docs/plan/10). Falls back to a
    /// documented per-device heuristic (<see cref="TikTokSliderPixelScanner.AssumedInsetFractionOfHeight" />)
    /// when the screenshot capture or the scan itself fails, so a transient screencap problem still
    /// produces a tap rather than aborting the mix. Either way the tap point is clamped inside both the
    /// track and the screen -- never at or past the last column, which the device silently drops (the bug
    /// this replaces: <c>UiBounds.PointAtHorizontalFraction(1.0)</c> lands exactly on <paramref name="bounds" />'s
    /// own right edge, one column past the screen for a full-width SeekBar).</summary>
    private static async Task<Result> TapDrawnTrackFractionAsync(
        UiDriver ui, UiBounds bounds, double fraction, CancellationToken cancellationToken)
    {
        var screenshot = await ui.CaptureRawScreenshotAsync(cancellationToken).ConfigureAwait(false);
        TikTokSliderPixelScanner.TrackExtents extents;
        int screenWidth;
        if (screenshot.IsSuccess && TikTokSliderPixelScanner.TryScanTrackExtents(screenshot.Value, bounds) is { } scanned)
        {
            extents = scanned;
            screenWidth = screenshot.Value.Width;
        }
        else
        {
            var inset = (int)Math.Round(bounds.Height * TikTokSliderPixelScanner.AssumedInsetFractionOfHeight);
            extents = new TikTokSliderPixelScanner.TrackExtents(bounds.Left + inset, bounds.Right - inset);
            screenWidth = bounds.Right; // Best available guess: TikTok's SeekBar spans the full screen width.
        }

        var target = extents.Left + (int)Math.Round(fraction * extents.Width);
        var clampedToTrack = Math.Clamp(target, extents.Left, extents.Right);
        var x = Math.Clamp(clampedToTrack, 0, screenWidth - 1);
        var y = bounds.Top + (bounds.Height / 2);

        return await ui.TapPointAsync(new UiPoint(x, y), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads <paramref name="sliderSelectorName" />'s current thumb position via a raw
    /// screenshot pixel scan, without tapping anything. Used both by <see cref="ApplyAsync" /> (right
    /// after a tap) and by <see cref="TikTokAndroidAutomation.VerifyAudioMixAsync" /> (no tap at all,
    /// just a read-back). Waits <see cref="_settleDelay" /> first, through <see cref="UiDriver.Clock" />,
    /// so a screenshot taken right after a tap does not catch the thumb mid-slide-animation. A screenshot
    /// capture failure degrades to an ambiguous (null) read rather than a hard failure, so a transient
    /// screencap problem becomes "Unverified", not a crash.</summary>
    internal static async Task<Result<int?>> ReadBackAsync(UiDriver ui, string sliderSelectorName, CancellationToken cancellationToken)
    {
        var slider = await ui.ResolveAsync(sliderSelectorName, cancellationToken).ConfigureAwait(false);
        if (slider.IsFailure)
        {
            return Result<int?>.Failure(slider.Error);
        }

        await ui.Clock.DelayAsync(_settleDelay, cancellationToken).ConfigureAwait(false);

        var screenshot = await ui.CaptureRawScreenshotAsync(cancellationToken).ConfigureAwait(false);
        if (screenshot.IsFailure)
        {
            return Result<int?>.Success(null);
        }

        var fraction = TikTokSliderPixelScanner.TryScanFraction(screenshot.Value, slider.Value.Node.Bounds);
        return Result<int?>.Success(fraction is { } f ? (int)Math.Round(f * 100) : null);
    }

    private static AudioMix? PartialObservedMix(int? original, int? music) =>
        original is { } o && music is { } m ? new AudioMix(new Percentage(o), new Percentage(m)) : null;
}
