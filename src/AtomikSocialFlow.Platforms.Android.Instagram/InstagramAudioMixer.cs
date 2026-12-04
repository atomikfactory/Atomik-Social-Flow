using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>
/// Applies an <see cref="AudioMix" /> through Instagram's volume cards (docs/plan/09-tiktok-instagram.md
/// I7-I9). Unlike YouTube's single sheet with two sliders, Instagram shows <b>one slider per card</b>:
/// the music track's card (opened by <c>InstagramAndroidAutomation.ConfigureAudioMixAsync</c> before
/// calling <see cref="ApplyAsync" />) and, separately, the "Video Clip" row's own Volume option for the
/// original audio. A single tap on <c>volume_control_card_slider</c> does nothing (I8): the slider
/// must be <em>dragged</em> from its current thumb position to the target with <see cref="UiDriver.DragAsync" />,
/// then corrected linearly from the read-back (<c>volume_control_card_slider_value</c> has an inner
/// inset, so a bounds-fraction target does not land exactly). <see cref="AudioMixOutcome.Applied" /> is
/// only returned once both sliders read back within +/-1 of their targets (a small drag-precision
/// tolerance the survey's own recorded correction did not fully close in one attempt); anything else is
/// <see cref="AudioMixOutcome.Unverified" />, never a guessed success (R5).
/// </summary>
public sealed class InstagramAudioMixer : IAudioMixer
{
    private const int MaxCorrectionAttempts = 3;
    private const int ConvergenceTolerance = 1;
    private static readonly TimeSpan _dragDuration = TimeSpan.FromMilliseconds(300);

    /// <summary>How far inside the slider's bounds a drag starts, so the touch lands on the slider itself.</summary>
    private const int DragStartInsetPx = 4;

    /// <summary>Time-bar drags towards 0:00 before giving up on the video track's audio toggle (each drag covers about
    /// three quarters of the screen, roughly 20 s of timeline on the Pixel 11).</summary>
    private const int MaxScrollsToTimelineStart = 4;

    /// <summary>How long the video clip's own "Volume" option gets to show a card before this mixer
    /// concludes it does not (matches the survey, I9, where it never opened one; no fixture records
    /// either the open or the definitely-closed state, so this timeout is a generic, best-effort
    /// detection rather than one read from a recorded screen).</summary>
    private static readonly TimeSpan _videoClipVolumeCardTimeout = TimeSpan.FromSeconds(2);

    /// <inheritdoc />
    public async Task<Result<AudioMixOutcome>> ApplyAsync(UiDriver ui, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(mix);

        // Precondition (mirrors IAudioMixer's contract): the music track's Volume card is already open.
        var music = await ApplyToOpenSliderAsync(ui, mix.AddedMusicVolume, cancellationToken).ConfigureAwait(false);
        if (music.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(music.Error);
        }

        var doneMusic = await ui.TapAsync(InstagramSelectors.AudioVolumeDoneButton, cancellationToken).ConfigureAwait(false);
        if (doneMusic.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(doneMusic.Error);
        }

        var musicConverged = Math.Abs(music.Value - mix.AddedMusicVolume.Value) <= ConvergenceTolerance;

        var clipCard = await OpenVideoClipVolumeCardAsync(ui, cancellationToken).ConfigureAwait(false);
        if (clipCard.IsFailure && clipCard.Error.Code == CardNotShownCode)
        {
            // Adding music mutes the clip's own audio (the narration; Pixel 11 Pro, Instagram 448): its Volume option
            // greys out and opens nothing, which is what the survey saw as I9. Unmute it from the video track's toggle
            // at the timeline start, then try the card once more.
            var unmute = await UnmuteVideoTrackAsync(ui, cancellationToken).ConfigureAwait(false);
            clipCard = unmute.IsSuccess ? await OpenVideoClipVolumeCardAsync(ui, cancellationToken).ConfigureAwait(false) : Result.Failure(unmute.Error);
        }

        if (clipCard.IsFailure)
        {
            return Result<AudioMixOutcome>.Success(new AudioMixOutcome.Unverified(
                DescribeMusicOnly(music.Value, musicConverged)
                    + $" The video clip's own volume could not be opened ({clipCard.Error.Message}); check that the clip audio is on and at the requested level.",
                new AudioMix(mix.OriginalVolume, new Percentage(music.Value))));
        }

        var original = await ApplyToOpenSliderAsync(ui, mix.OriginalVolume, cancellationToken).ConfigureAwait(false);
        if (original.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(original.Error);
        }

        var doneOriginal = await ui.TapAsync(InstagramSelectors.AudioVolumeDoneButton, cancellationToken).ConfigureAwait(false);
        if (doneOriginal.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(doneOriginal.Error);
        }

        var observedMix = new AudioMix(new Percentage(original.Value), new Percentage(music.Value));
        var originalConverged = Math.Abs(original.Value - mix.OriginalVolume.Value) <= ConvergenceTolerance;
        if (originalConverged && musicConverged)
        {
            return Result<AudioMixOutcome>.Success(new AudioMixOutcome.Applied(observedMix));
        }

        return Result<AudioMixOutcome>.Success(new AudioMixOutcome.Unverified(
            $"Sliders read {original.Value}%/{music.Value}% after correction; requested "
                + $"{mix.OriginalVolume.Value}%/{mix.AddedMusicVolume.Value}% (+/-{ConvergenceTolerance} tolerance).",
            observedMix));
    }

    private const string CardNotShownCode = "Instagram.ClipVolumeCardNotShown";

    /// <summary>Selects the video clip and taps its Volume option, succeeding once a volume card shows. Fails with
    /// <see cref="CardNotShownCode" /> when the option opens nothing (the clip's audio is muted).</summary>
    private static async Task<Result> OpenVideoClipVolumeCardAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var tapVideoClip = await ui.TapAsync(InstagramSelectors.TimelineVideoClipRow, cancellationToken).ConfigureAwait(false);
        if (tapVideoClip.IsFailure)
        {
            return new Error(tapVideoClip.Error.Code, $"could not select the video clip: {tapVideoClip.Error.Message}");
        }

        var tapVolumeOption = await ui.TapAsync(InstagramSelectors.TimelineVolumeOptionRow, cancellationToken).ConfigureAwait(false);
        if (tapVolumeOption.IsFailure)
        {
            return new Error(tapVolumeOption.Error.Code, $"its Volume option was not reachable: {tapVolumeOption.Error.Message}");
        }

        var cardShown = await ui.WaitForSelectorAsync(InstagramSelectors.AudioVolumeSliderValue, _videoClipVolumeCardTimeout, cancellationToken)
            .ConfigureAwait(false);
        return cardShown.IsSuccess ? Result.Success() : new Error(CardNotShownCode, "its Volume option opened no card");
    }

    /// <summary>Leaves the clip's options, scrolls the timeline back to 0:00 by dragging the time bar (never a track: a
    /// drag there trims or moves clips) until the video track's audio toggle shows, and taps it once.</summary>
    private static async Task<Result> UnmuteVideoTrackAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var back = await ui.TapAsync(InstagramSelectors.TimelineBackButton, cancellationToken).ConfigureAwait(false);
        if (back.IsFailure)
        {
            return back;
        }

        for (var scroll = 0; ; scroll++)
        {
            var toggle = await ui.ResolveAsync(InstagramSelectors.TimelineVideoTrackAudioToggle, cancellationToken).ConfigureAwait(false);
            if (toggle.IsSuccess)
            {
                return await ui.TapNodeAsync(toggle.Value.Node, cancellationToken).ConfigureAwait(false);
            }

            if (scroll >= MaxScrollsToTimelineStart)
            {
                return new Error(toggle.Error.Code, "the video track's audio toggle never showed at the timeline start");
            }

            var timebar = await ui.ResolveAsync(InstagramSelectors.TimelineTimebar, cancellationToken).ConfigureAwait(false);
            if (timebar.IsFailure)
            {
                return timebar.ToResult();
            }

            var bar = timebar.Value.Node.Bounds;
            var y = bar.Center.Y;
            var drag = await ui.DragAsync(
                new UiPoint(bar.Left + (bar.Width / 5), y), new UiPoint(bar.Right - 1 - (bar.Width / 20), y), _dragDuration, cancellationToken).ConfigureAwait(false);
            if (drag.IsFailure)
            {
                return drag;
            }
        }
    }

    private static string DescribeMusicOnly(int observedMusic, bool converged) =>
        converged
            ? $"Music volume applied at {observedMusic}%."
            : $"Music volume read {observedMusic}% and did not converge within tolerance.";

    /// <summary>Drags <c>volume_control_card_slider</c> from its current thumb position toward
    /// <paramref name="target" />, re-reading <c>volume_control_card_slider_value</c> and correcting
    /// the target fraction linearly from the residual error, up to <see cref="MaxCorrectionAttempts" />
    /// times. Assumes a volume card (with exactly this one slider) is already open.</summary>
    private static async Task<Result<int>> ApplyToOpenSliderAsync(UiDriver ui, Percentage target, CancellationToken cancellationToken)
    {
        var initialValue = await ui.ResolveAsync(InstagramSelectors.AudioVolumeSliderValue, cancellationToken).ConfigureAwait(false);
        if (initialValue.IsFailure)
        {
            return Result<int>.Failure(initialValue.Error);
        }

        var observed = ParsePercent(initialValue.Value.Node.Text);
        double? pixelsPerPoint = null;

        for (var attempt = 1; attempt <= MaxCorrectionAttempts && Math.Abs(target.Value - observed) > ConvergenceTolerance; attempt++)
        {
            var slider = await ui.ResolveAsync(InstagramSelectors.AudioVolumeSlider, cancellationToken).ConfigureAwait(false);
            if (slider.IsFailure)
            {
                return Result<int>.Failure(slider.Error);
            }

            // The slider moves by the drag's distance, wherever the drag starts (Pixel 11 Pro, Instagram 448: ~7.1 px
            // per point on bounds 805 px wide), and a drag starting on bounds.Right (exclusive) misses it entirely.
            // So each drag starts just inside the slider, on the side that leaves room for the move; the first uses
            // the bounds width as the scale estimate, every later one the scale the previous drag revealed.
            var bounds = slider.Value.Node.Bounds;
            var scale = pixelsPerPoint ?? (bounds.Width / 100.0);
            var delta = target.Value - observed;
            var dragPixels = (int)Math.Round(delta * scale);
            var startX = dragPixels < 0 ? bounds.Right - 1 - DragStartInsetPx : bounds.Left + DragStartInsetPx;
            var y = bounds.Center.Y;
            var drag = await ui.DragAsync(new UiPoint(startX, y), new UiPoint(Math.Max(0, startX + dragPixels), y), _dragDuration, cancellationToken)
                .ConfigureAwait(false);
            if (drag.IsFailure)
            {
                return Result<int>.Failure(drag.Error);
            }

            var reread = await ui.ResolveAsync(InstagramSelectors.AudioVolumeSliderValue, cancellationToken).ConfigureAwait(false);
            if (reread.IsFailure)
            {
                return Result<int>.Failure(reread.Error);
            }

            var previous = observed;
            observed = ParsePercent(reread.Value.Node.Text);

            // Learn the real scale only from a move that did not stop at either end of the slider.
            var moved = observed - previous;
            if (moved != 0 && observed is > 0 and < 100 && Math.Sign(moved) == Math.Sign(dragPixels))
            {
                pixelsPerPoint = Math.Abs(dragPixels) / (double)Math.Abs(moved);
            }
        }

        return observed;
    }

    private static int ParsePercent(string text) => int.Parse(text, NumberStyles.Integer, CultureInfo.InvariantCulture);
}
