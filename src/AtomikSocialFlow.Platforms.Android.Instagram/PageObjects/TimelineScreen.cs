using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The clip timeline (docs/plan/09-tiktok-instagram.md I6-I9), opened from the editor's
/// "Edit video" button. A video preview keeps <c>uiautomator dump</c> from idling until the preview
/// is paused (X3); every read on this screen pauses first.</summary>
internal sealed class TimelineScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Pauses the timeline's preview if it is currently playing (a no-op when the "Play"
    /// overlay is already visible, i.e. it is already paused).</summary>
    public Task<Result> PausePreviewAsync(CancellationToken cancellationToken) =>
        _ui.PausePreviewIfPresentAsync(InstagramSelectors.TimelinePauseButton, InstagramSelectors.TimelinePlayButton, cancellationToken);

    /// <summary>Dismisses the one-time "Swipe up or down to adjust preview size — Got it" hint
    /// (X5) if it is currently showing; a no-op otherwise. Not exercised by a recorded fixture (the
    /// survey did not capture it) — a generic, best-effort dismissal, same idiom as
    /// <see cref="ShareScreenScreen.DismissDownloadPrivacyNuxIfPresentAsync" />.</summary>
    public async Task<Result> DismissPreviewSizeNuxIfPresentAsync(CancellationToken cancellationToken)
    {
        var resolved = await _ui.ResolveAsync(InstagramSelectors.TimelineNuxGotItButton, cancellationToken).ConfigureAwait(false);
        if (resolved.IsFailure)
        {
            return Result.Success();
        }

        return await _ui.TapNodeAsync(resolved.Value.Node, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the audio-track row's label ("&lt;title&gt;&#160;&#160;&#160;&lt;artist&gt;"),
    /// used both to confirm a selection and to locate the row for tapping.</summary>
    public Task<Result<string>> ReadAudioTrackRowTextAsync(CancellationToken cancellationToken) =>
        _ui.ReadTextAsync(InstagramSelectors.TimelineAudioTrackRow, cancellationToken);

    /// <summary>Taps the audio-track row to open its Delete/Volume/Fade/Beats/Replace options.</summary>
    public Task<Result> TapAudioTrackRowAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.TimelineAudioTrackRow, cancellationToken);

    /// <summary>Taps the "Volume" option (shown after tapping the audio-track row, or the video
    /// clip row).</summary>
    public Task<Result> TapVolumeOptionAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.TimelineVolumeOptionRow, cancellationToken);

    /// <summary>Taps "Close" to leave the timeline and return to the editor.</summary>
    public Task<Result> TapCloseAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.TimelineCloseButton, cancellationToken);
}
