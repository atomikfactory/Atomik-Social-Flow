using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>
/// Drives the native Instagram app through the survey's recorded path (docs/plan/09-tiktok-instagram.md
/// §2) to prepare a Reel and stop once the review screen (with the "Next"/share control visible) is
/// reached. Never taps <c>share.shareButton</c> — it is marked <c>forbidden</c> in the selector
/// catalog, so <see cref="UiDriver" /> would throw <see cref="ForbiddenActionException" /> before any
/// ADB call if a page object ever tried. <c>share.saveDraftButton</c> is tapped only by
/// <see cref="SaveDraftAsync" /> (FR-13), from the confirmed review screen.
/// </summary>
public sealed class InstagramAndroidAutomation : IMobilePlatformAutomation
{
    private const string PackageName = "com.instagram.android";
    private const string ReelShareHandlerComponent = "com.instagram.android/com.instagram.share.handleractivity.ReelShareHandlerActivity";
    private static readonly TimeSpan _screenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _shortScreenTimeout = TimeSpan.FromSeconds(5);
    private const double ScreenMatchConfidenceThreshold = 0.8;

    /// <summary>I11/I12: bounded like YouTube's five Back presses, so an unanticipated screen loop
    /// cannot spin forever. The longest recorded chain back to Home is four hops (e.g. Timeline -&gt;
    /// Editor -&gt; SaveDraftSheet -&gt; GalleryPicker -&gt; Home), so five leaves one spare round trip.</summary>
    private const int MaxHomeRecoveryAttempts = 5;

    /// <summary>docs/plan/11: <see cref="LeaveMusicPickerAsync" />'s own bound. A first Back on
    /// <see cref="InstagramSelectors.Screens.AudioSearchResults" /> may only hide the keyboard (I2/I3),
    /// so reaching the editor can take a couple of extra Back presses beyond the recorded picker chain
    /// (AudioBrowser -&gt; AudioSearchResults -&gt; AudioPreviewBar -&gt; AudioTrimmer is already four hops);
    /// six leaves headroom without looping forever on an unrecognised screen.</summary>
    private const int MaxLeaveMusicPickerActions = 6;

    /// <summary>Local to this class, like <see cref="InstagramAudioMixer" />'s own error codes: this path has
    /// no shared <c>AutomationErrorCodes</c> entry (docs/plan/11 gives the literal code to use).</summary>
    private const string MusicExitFailedCode = "Music.ExitFailed";

    /// <summary>Every screen <see cref="LeaveMusicPickerAsync" /> leaves by pressing Back only — never the
    /// trimmer's "Done" (which would attach the track). <see cref="InstagramSelectors.Screens.Editor" /> is
    /// handled separately: reaching it ends the loop instead of pressing anything more.</summary>
    private static readonly IReadOnlyList<string> _musicPickerBackScreens =
    [
        InstagramSelectors.Screens.AudioBrowser,
        InstagramSelectors.Screens.AudioSearchResults,
        InstagramSelectors.Screens.AudioPreviewBar,
        InstagramSelectors.Screens.AudioTrimmer,
    ];

    /// <summary>Every screen <see cref="OpenAppAsync" />'s recovery loop recognises: <see cref="InstagramSelectors.Screens.Home" />
    /// itself, and every screen a previous, interrupted session could leave Instagram showing
    /// (docs/plan/09-tiktok-instagram.md I11/I12; docs/instagram-automation.md "Recovery from a dirty
    /// phone").</summary>
    private static readonly IReadOnlyList<string> _recoveryScreens =
    [
        InstagramSelectors.Screens.Home,
        InstagramSelectors.Screens.ShareScreen,
        InstagramSelectors.Screens.Editor,
        InstagramSelectors.Screens.Timeline,
        InstagramSelectors.Screens.AudioBrowser,
        InstagramSelectors.Screens.SaveDraftSheet,
        InstagramSelectors.Screens.GalleryPicker,
        InstagramSelectors.Screens.AudiencePicker,
        InstagramSelectors.Screens.AudienceCloseFriendsNux,
        InstagramSelectors.Screens.TimelinePreviewSizeNux,
    ];

    private readonly IUiDriverFactory _uiDriverFactory;
    private readonly InstagramSelectorCatalog _catalog;
    private readonly InstagramMusicMatcher _musicMatcher;
    private readonly InstagramAudioMixer _audioMixer;
    private readonly ILogger<InstagramAndroidAutomation> _logger;
    private readonly AndroidAutomationOptions _options;

    /// <summary>Creates the automation with its collaborators (all resolved through DI via
    /// <see cref="ServiceCollectionExtensions.AddInstagramAndroid" />). <paramref name="options" />
    /// decides what to do with an interrupted session's unsaved edits; null means the defaults
    /// (never discard).</summary>
    public InstagramAndroidAutomation(
        IUiDriverFactory uiDriverFactory,
        InstagramSelectorCatalog catalog,
        InstagramMusicMatcher musicMatcher,
        InstagramAudioMixer audioMixer,
        ILogger<InstagramAndroidAutomation> logger,
        AndroidAutomationOptions? options = null)
    {
        _options = options ?? new AndroidAutomationOptions();
        ArgumentNullException.ThrowIfNull(catalog);
        _uiDriverFactory = uiDriverFactory;
        _catalog = catalog;
        _musicMatcher = musicMatcher;
        _audioMixer = audioMixer;
        _logger = logger;
    }

    /// <inheritdoc />
    public Platform Platform => Platform.Instagram;

    /// <inheritdoc />
    public PlatformCapabilities Capabilities => InstagramCapabilities.Value;

    /// <inheritdoc />
    public async Task<Result<PlatformSession>> OpenAppAsync(DeviceInfo device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var ui = _uiDriverFactory.Create(device.Serial, _catalog.Value);

        var locked = await ui.IsDeviceLockedAsync(cancellationToken).ConfigureAwait(false);
        if (locked.IsSuccess && locked.Value)
        {
            return new Error(
                AutomationErrorCodes.DeviceLocked,
                "The phone is locked (or asleep). Wake it, unlock it, keep it unlocked for the few minutes the run takes, then press Retry.");
        }

        var launch = await ui.LaunchActivityAsync(AndroidIntent.LaunchPackage(PackageName), cancellationToken).ConfigureAwait(false);
        if (launch.IsFailure)
        {
            return Result<PlatformSession>.Failure(launch.Error);
        }

        // I11/I12: a previous, interrupted run can leave Instagram on the share screen, the editor, the
        // timeline, the audio browser, the leave-editor "Save draft?" sheet, or Instagram's own gallery
        // picker (reached from "Start over"). OpenCreatorAsync's share intent only lands cleanly in a
        // fresh Editor, so it must not be called until one of those is cleared back to Home.
        var home = await RecoverToHomeAsync(ui, cancellationToken).ConfigureAwait(false);
        if (IsRecoverable(home))
        {
            home = await RestartToHomeAsync(ui, cancellationToken).ConfigureAwait(false);
        }

        return home.IsFailure
            ? Result<PlatformSession>.Failure(home.Error)
            : Result<PlatformSession>.Success(new PlatformSession(device.Serial, Platform.Instagram));
    }

    /// <summary>Recovers from whatever a previous, interrupted session left Instagram showing: each
    /// recognised screen (see <see cref="_recoveryScreens" />) gets exactly one action, then the
    /// resulting screen is re-detected, bounded to <see cref="MaxHomeRecoveryAttempts" /> round trips.
    /// The "Save draft?" sheet is a deliberate dead end for this loop (see
    /// <see cref="RunRecoveryActionAsync" />): by default it stops with guidance instead of tapping
    /// anything, and — like YouTube's <c>DiscardEditsPrompt</c>, whose Back press only cancels the
    /// sheet — this loop never presses Back on it either, so it can never be silently escaped.</summary>
    private async Task<Result<PlatformScreen>> RecoverToHomeAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var current = await ui.WaitForAnyScreenAsync(_recoveryScreens, _screenTimeout, cancellationToken).ConfigureAwait(false);

        for (var attempt = 0; attempt < MaxHomeRecoveryAttempts; attempt++)
        {
            if (current.IsFailure)
            {
                return current;
            }

            if (string.Equals(current.Value.Name, InstagramSelectors.Screens.Home, StringComparison.Ordinal))
            {
                return current;
            }

            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    "OpenAppAsync: recovering from '{Screen}' towards Home ({Attempt}/{Max}).",
                    current.Value.Name, attempt + 1, MaxHomeRecoveryAttempts);
            }

            var action = await RunRecoveryActionAsync(ui, current.Value.Name, cancellationToken).ConfigureAwait(false);
            if (action.IsFailure)
            {
                return Result<PlatformScreen>.Failure(action.Error);
            }

            current = await ui.WaitForAnyScreenAsync(_recoveryScreens, _shortScreenTimeout, cancellationToken).ConfigureAwait(false);
        }

        return current.IsSuccess
            ? new Error(
                AutomationErrorCodes.ScreenNotReached,
                $"Instagram was still on '{current.Value.Name}' after {MaxHomeRecoveryAttempts} recovery attempts.")
            : current;
    }

    /// <summary>The single action taken for one iteration of <see cref="RecoverToHomeAsync" />'s loop.
    /// Every screen but <see cref="InstagramSelectors.Screens.SaveDraftSheet" /> performs its one known
    /// escape (I11/I12) unconditionally; the "Save draft?" sheet only taps "Start over" (never "Save
    /// draft", which stays <c>forbidden</c>) under <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" />,
    /// and otherwise stops with <see cref="AutomationErrorCodes.DraftPromptShown" /> guidance naming
    /// all three of the sheet's rows, without tapping or pressing Back on it.</summary>
    private async Task<Result> RunRecoveryActionAsync(UiDriver ui, string screenName, CancellationToken cancellationToken)
    {
        if (string.Equals(screenName, InstagramSelectors.Screens.ShareScreen, StringComparison.Ordinal))
        {
            // I12: leaving the share screen with Back returns to the editor (or the timeline, if it was open).
            return await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.Timeline, StringComparison.Ordinal))
        {
            return await new TimelineScreen(ui).TapCloseAsync(cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.AudioBrowser, StringComparison.Ordinal))
        {
            return await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.Editor, StringComparison.Ordinal))
        {
            return await new EditorScreen(ui).TapCancelAsync(cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.SaveDraftSheet, StringComparison.Ordinal))
        {
            if (!_options.DiscardExistingDraftOnEntry)
            {
                return new Error(
                    AutomationErrorCodes.DraftPromptShown,
                    "Instagram is asking what to do with the draft of an interrupted Reels session ('Start over' / "
                    + "'Save draft' / 'Keep editing'). Choose on the phone, then run Prepare Short again. Enable "
                    + "'discard existing drafts' in settings to let the automation choose 'Start over' automatically.");
            }

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation(
                    "OpenAppAsync: discarding the draft of an interrupted Reels session with 'Start over' (DiscardExistingDraftOnEntry is on).");
            }

            return await new SaveDraftSheetScreen(ui).TapStartOverAsync(cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.GalleryPicker, StringComparison.Ordinal))
        {
            return await new GalleryPickerScreen(ui).TapBackToHomeAsync(cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.AudiencePicker, StringComparison.Ordinal)
            || string.Equals(screenName, InstagramSelectors.Screens.AudienceCloseFriendsNux, StringComparison.Ordinal))
        {
            // FR-14 was interrupted in the Audience picker (or its one-time notice): Back returns towards the share screen.
            return await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.TimelinePreviewSizeNux, StringComparison.Ordinal))
        {
            return await new TimelineScreen(ui).DismissPreviewSizeNuxIfPresentAsync(cancellationToken).ConfigureAwait(false);
        }

        // Unreachable: every name in _recoveryScreens other than Home (handled by the caller before
        // this method is called) is covered above.
        throw new InvalidOperationException($"No recovery action is defined for screen '{screenName}'.");
    }

    /// <summary>Last resort when <see cref="RecoverToHomeAsync" /> could not reach Home (an
    /// unrecognised screen, or the loop exhausting <see cref="MaxHomeRecoveryAttempts" /> attempts).
    /// Mirrors YouTube's and TikTok's same-named method: force-stopping discards whatever unsaved
    /// state Instagram held, so it is only done under
    /// <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" />; otherwise the run stops
    /// with guidance instead of killing the app.</summary>
    private async Task<Result<PlatformScreen>> RestartToHomeAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        if (!_options.DiscardExistingDraftOnEntry)
        {
            return new Error(
                AutomationErrorCodes.DraftPromptShown,
                "Instagram is on a screen the automation does not recognise and could not bring to Home. On the "
                + "phone, close what Instagram is showing (or swipe the app away) so it opens on its main feed, "
                + "then run Prepare Short again. Enable 'discard existing drafts' in settings to let the "
                + "automation restart Instagram itself in this situation.");
        }

        _logger.LogInformation(
            "OpenAppAsync: Home not reachable through the recovery loop; force-stopping and relaunching Instagram (DiscardExistingDraftOnEntry is on).");
        var stop = await ui.ForceStopAppAsync(PackageName, cancellationToken).ConfigureAwait(false);
        if (stop.IsFailure)
        {
            return Result<PlatformScreen>.Failure(stop.Error);
        }

        var relaunch = await ui.LaunchActivityAsync(AndroidIntent.LaunchPackage(PackageName), cancellationToken).ConfigureAwait(false);
        if (relaunch.IsFailure)
        {
            return Result<PlatformScreen>.Failure(relaunch.Error);
        }

        return await ui.WaitForScreenAsync(InstagramSelectors.Screens.Home, _screenTimeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A failed recovery is worth a last-resort restart unless it is the deliberate stop on
    /// the "Save draft?" sheet, which only the user (or the discard setting, applied earlier by
    /// <see cref="RunRecoveryActionAsync" />) may resolve.</summary>
    private static bool IsRecoverable(Result<PlatformScreen> wait) =>
        wait.IsFailure && !string.Equals(wait.Error.Code, AutomationErrorCodes.DraftPromptShown, StringComparison.Ordinal);

    /// <inheritdoc />
    public async Task<Result> OpenCreatorAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(video);

        // Sends the share intent and waits for the Editor (X1) unconditionally: it tolerates starting
        // from Home (the normal case) and relies on OpenAppAsync having already cleared any leftover
        // creation screen first, rather than checking or branching on the screen it starts from itself.
        if (string.IsNullOrEmpty(video.ContentUri))
        {
            throw new ArgumentException(
                "DeviceVideoReference.ContentUri is required for Instagram's share-intent entry (X1); a transfer that only returned a remote path cannot open the Reels editor.",
                nameof(video));
        }

        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var launch = await ui.LaunchActivityAsync(AndroidIntent.ShareVideo(ReelShareHandlerComponent, video.ContentUri), cancellationToken)
            .ConfigureAwait(false);
        if (launch.IsFailure)
        {
            return launch;
        }

        var waitEditor = await ui.WaitForScreenAsync(InstagramSelectors.Screens.Editor, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitEditor.ToResult();
    }

    /// <inheritdoc />
    public async Task<Result> SelectVideoAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(video);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // The share intent already selected the transferred clip (X1); confirm the preview loaded it.
        var resolved = await new EditorScreen(ui).ResolvePreviewContainerAsync(cancellationToken).ConfigureAwait(false);
        return resolved.ToResult();
    }

    /// <inheritdoc />
    public async Task<Result<MusicSelectionOutcome>> SelectMusicAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selection);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new EditorScreen(ui);

        var tapAddMusic = await editor.TapAddMusicButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapAddMusic.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapAddMusic.Error);
        }

        var waitBrowser = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudioBrowser, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitBrowser.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitBrowser.Error);
        }

        var picker = new AudioPickerScreen(ui);

        // I3: "<artist> <title>" first; when nothing confident matches, retry once with the title
        // alone (the artist's own uploaded tracks match reliably either way). An Ambiguous result is
        // not retried: narrowing the query would not make several already-confident candidates fewer.
        MatchResult match = new MatchResult.NotFound([]);
        IReadOnlyList<(UiNode Node, MusicCandidate Candidate)> rowsForMatch = [];
        foreach (var query in new[] { selection.Query, selection.Track.Title }.Distinct(StringComparer.Ordinal))
        {
            var search = await picker.SearchAsync(query, cancellationToken).ConfigureAwait(false);
            if (search.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(search.Error);
            }

            var waitResults = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudioSearchResults, _screenTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (waitResults.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(waitResults.Error);
            }

            var rows = await picker.WaitForResultRowsAsync(InstagramSelectors.AudioSearchResultsContainer, _screenTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (rows.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(rows.Error);
            }

            rowsForMatch = rows.Value;
            match = _musicMatcher.Match(selection.Track, rows.Value.Select(r => r.Candidate).ToList());

            if (match is not MatchResult.NotFound)
            {
                break;
            }

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("SelectMusicAsync: no confident match for '{Query}'; retrying with the title alone.", query);
            }
        }

        switch (match)
        {
            case MatchResult.Selected selected:
                return await SelectMatchedRowAsync(ui, picker, rowsForMatch, selected, selection.Query, cancellationToken).ConfigureAwait(false);

            case MatchResult.NotFound notFound:
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation(
                        "SelectMusicAsync: no confident match for '{Query}' among {Count} result rows; leaving the picker open for manual action.",
                        selection.Query, notFound.Candidates.Count);
                }

                return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.NotFound(
                    selection.Query, notFound.Candidates.Select(c => c.Label).ToList()));

            case MatchResult.Ambiguous ambiguous:
                return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.Ambiguous(
                    ambiguous.Candidates.Select(c => c.Label).ToList()));

            default:
                throw new InvalidOperationException($"Unhandled {nameof(MatchResult)} case '{match.GetType().Name}'.");
        }
    }

    /// <summary>I4: tap the matched row, verify the preview bar's "Select track" arrow matches it,
    /// tap it, verify the trimmer shows the same title/artist, then Done.</summary>
    private static async Task<Result<MusicSelectionOutcome>> SelectMatchedRowAsync(
        UiDriver ui,
        AudioPickerScreen picker,
        IReadOnlyList<(UiNode Node, MusicCandidate Candidate)> rows,
        MatchResult.Selected selected,
        string query,
        CancellationToken cancellationToken)
    {
        var row = rows.First(r => r.Candidate == selected.Candidate);
        var tapRow = await picker.TapRowAsync(row.Node, cancellationToken).ConfigureAwait(false);
        if (tapRow.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapRow.Error);
        }

        var waitPreviewBar = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudioPreviewBar, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitPreviewBar.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitPreviewBar.Error);
        }

        var previewLabel = await picker.ReadPreviewBarSelectTapTargetAsync(cancellationToken).ConfigureAwait(false);
        if (previewLabel.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(previewLabel.Error);
        }

        var expectedPreviewLabel = $"Select track {selected.Candidate.Title} by {selected.Candidate.Channel}";
        if (!string.Equals(previewLabel.Value, expectedPreviewLabel, StringComparison.Ordinal))
        {
            return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.NotFound(
                query, [$"Expected the preview bar to read '{expectedPreviewLabel}' but found '{previewLabel.Value}'."]));
        }

        var tapSelectTapTarget = await picker.TapPreviewBarSelectTapTargetAsync(cancellationToken).ConfigureAwait(false);
        if (tapSelectTapTarget.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapSelectTapTarget.Error);
        }

        var waitTrimmer = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudioTrimmer, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitTrimmer.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitTrimmer.Error);
        }

        var trimmer = new AudioTrimmerScreen(ui);
        var readTitle = await trimmer.ReadSongTitleAsync(cancellationToken).ConfigureAwait(false);
        var readArtist = await trimmer.ReadTrackArtistAsync(cancellationToken).ConfigureAwait(false);
        var matchedLabel = readTitle.IsSuccess && readArtist.IsSuccess
            ? $"{readTitle.Value} by {readArtist.Value}"
            : selected.Candidate.Label;

        var tapDone = await trimmer.TapDoneAsync(cancellationToken).ConfigureAwait(false);
        if (tapDone.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapDone.Error);
        }

        var waitEditor = await ui.WaitForScreenAsync(InstagramSelectors.Screens.Editor, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitEditor.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitEditor.Error);
        }

        return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.Selected(matchedLabel, selected.Score));
    }

    /// <inheritdoc />
    public async Task<Result<MusicVerification>> VerifyMusicSelectedAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selection);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // I5: the editor itself shows no readable label once music is added; the timeline's own
        // audio-track row (I6) is the only verification point.
        var opened = await OpenPausedTimelineAsync(ui, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return Result<MusicVerification>.Failure(opened.Error);
        }

        var timeline = new TimelineScreen(ui);
        var read = await timeline.ReadAudioTrackRowTextAsync(cancellationToken).ConfigureAwait(false);

        var closed = await CloseTimelineAsync(ui, timeline, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            return Result<MusicVerification>.Failure(closed.Error);
        }

        if (read.IsFailure)
        {
            return Result<MusicVerification>.Success(new MusicVerification.Unverifiable("no audio-track row was found on the timeline."));
        }

        if (TitlesRoughlyMatch(read.Value, selection.Track.Title))
        {
            return Result<MusicVerification>.Success(new MusicVerification.Verified(read.Value));
        }

        return Result<MusicVerification>.Success(
            new MusicVerification.Mismatch($"Expected a title matching '{selection.Track.Title}' but found '{read.Value}'."));
    }

    /// <inheritdoc />
    public async Task<Result<MusicPickerExit>> LeaveMusicPickerAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        var current = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);

        for (var attempt = 0; attempt < MaxLeaveMusicPickerActions; attempt++)
        {
            if (current.IsFailure)
            {
                return new Error(
                    MusicExitFailedCode,
                    $"Could not detect the current screen while leaving Instagram's music picker: {current.Error.Message}");
            }

            if (current.Value.Confidence < ScreenMatchConfidenceThreshold)
            {
                return new Error(
                    MusicExitFailedCode,
                    $"Instagram was on an unexpected screen ('{current.Value.Name}', confidence {current.Value.Confidence:0.00}) while "
                        + "leaving the music picker; stopping without pressing anything further.");
            }

            if (string.Equals(current.Value.Name, InstagramSelectors.Screens.Editor, StringComparison.Ordinal))
            {
                // Never press Back here: on the editor (or the same-named EditorWithAudio, I5/below) Back
                // leaves the creation flow and raises the "Save draft?" prompt.
                return await LeaveEditorRemovingAnyAttachedSoundAsync(ui, cancellationToken).ConfigureAwait(false);
            }

            var action = await LeaveOneMusicPickerScreenAsync(ui, current.Value.Name, cancellationToken).ConfigureAwait(false);
            if (action is not Result resolvedAction)
            {
                return new Error(
                    MusicExitFailedCode,
                    $"Instagram was on an unexpected screen ('{current.Value.Name}') while leaving the music picker; "
                        + "stopping without pressing anything further.");
            }

            if (resolvedAction.IsFailure)
            {
                return Result<MusicPickerExit>.Failure(resolvedAction.Error);
            }

            current = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
        }

        return new Error(
            MusicExitFailedCode,
            current.IsSuccess
                ? $"Instagram was still on '{current.Value.Name}' after {MaxLeaveMusicPickerActions} attempts to leave the music picker."
                : $"Could not detect the current screen after {MaxLeaveMusicPickerActions} attempts to leave the music picker: {current.Error.Message}");
    }

    /// <summary>The single safe exit for one screen <see cref="LeaveMusicPickerAsync" /> recognises other than
    /// the editor. Returns null when <paramref name="screenName" /> is none of them (the caller then fails
    /// without pressing anything). Follow-up to docs/plan/11: the engine also calls
    /// <see cref="LeaveMusicPickerAsync" /> when <see cref="VerifyMusicSelectedAsync" /> (or
    /// <see cref="ConfigureAudioMixAsync" />/<see cref="VerifyAudioMixAsync" />) fails after a manual-action
    /// pause, and those open the timeline themselves, so a leftover <see cref="InstagramSelectors.Screens.Timeline" />,
    /// <see cref="InstagramSelectors.Screens.TimelineAudioOptions" /> or <see cref="InstagramSelectors.Screens.AudioVolumeCard" />
    /// must be left safely too — each by its own single dedicated control, never a hardware Back (whose effect on
    /// these screens is unconfirmed) and never Delete/Volume/Fade/Beats/Replace or "Done" (any of which could
    /// change or attach audio).</summary>
    private static async Task<Result?> LeaveOneMusicPickerScreenAsync(UiDriver ui, string screenName, CancellationToken cancellationToken)
    {
        if (string.Equals(screenName, InstagramSelectors.Screens.Timeline, StringComparison.Ordinal))
        {
            // The same safe exit OpenAppAsync's own dirty-phone recovery uses for a leftover Timeline.
            return await new TimelineScreen(ui).TapCloseAsync(cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.TimelineAudioOptions, StringComparison.Ordinal))
        {
            // "Back" only: the same control InstagramAudioMixer.UnmuteVideoTrackAsync already taps to leave this
            // exact menu, returning to the base Timeline — never Delete/Volume/Fade/Beats/Replace.
            return await ui.TapAsync(InstagramSelectors.TimelineBackButton, cancellationToken).ConfigureAwait(false);
        }

        if (string.Equals(screenName, InstagramSelectors.Screens.AudioVolumeCard, StringComparison.Ordinal))
        {
            // "Cancel" only, never "Done": ConfigureAudioMixAsync shows that leaving this card (there, with
            // "Done") returns straight to the base Timeline, with no intermediate options-menu screen.
            return await ui.TapAsync(InstagramSelectors.AudioVolumeCancelButton, cancellationToken).ConfigureAwait(false);
        }

        if (_musicPickerBackScreens.Contains(screenName, StringComparer.Ordinal))
        {
            // AudioBrowser / AudioSearchResults / AudioPreviewBar / AudioTrimmer: leave by Back only, never by
            // the trimmer's "Done" (which would attach the track). A first Back on AudioSearchResults may only
            // hide the keyboard (I2/I3); the next iteration re-detects and presses Back again if still there.
            return await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    /// <summary>Reached once <see cref="LeaveMusicPickerAsync" /> detects the editor. Instagram's editor shows
    /// no readable difference once music is added (I5; <see cref="InstagramSelectors.Screens" />'s own remark
    /// on "EditorWithAudio" being deliberately absent from the catalog), so the only way to tell the two states
    /// apart is what <see cref="VerifyMusicSelectedAsync" /> already does: open the timeline (paused) and read
    /// its audio-track row. No survey fixture ever recorded what Instagram shows after tapping the track row's
    /// own "Delete" option (docs/plan/09 §5.2's caution about unconfirmed destinations applies here too), so an
    /// attached track is reported back rather than removed by an unverified tap sequence (R5: never guess);
    /// the caller (the engine) warns the user to remove or replace it on the phone before publishing. Adding
    /// music is documented to mute the clip's own narration (<see cref="InstagramSelectors.TimelineVideoTrackAudioToggle" />,
    /// "docs/instagram-automation.md" "Audio mix"), which the returned label calls out since finding the track
    /// at all already confirms that consequence.</summary>
    private static async Task<Result<MusicPickerExit>> LeaveEditorRemovingAnyAttachedSoundAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var opened = await OpenPausedTimelineAsync(ui, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return new Error(MusicExitFailedCode, $"Could not open the timeline to check for an attached sound: {opened.Error.Message}");
        }

        var timeline = new TimelineScreen(ui);
        var audioRow = await timeline.ReadAudioTrackRowTextAsync(cancellationToken).ConfigureAwait(false);

        var closed = await CloseTimelineAsync(ui, timeline, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            return new Error(MusicExitFailedCode, $"Found the editor but could not close its timeline: {closed.Error.Message}");
        }

        if (audioRow.IsFailure)
        {
            return Result<MusicPickerExit>.Success(new MusicPickerExit.BackInEditor());
        }

        var soundLabel = string.IsNullOrWhiteSpace(audioRow.Value)
            ? "unknown audio"
            : $"{audioRow.Value} (adding it muted the clip's own narration)";
        return Result<MusicPickerExit>.Success(new MusicPickerExit.BackInEditorWithSound(soundLabel));
    }

    /// <inheritdoc />
    public async Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(mix);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        var opened = await OpenPausedTimelineAsync(ui, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(opened.Error);
        }

        var timeline = new TimelineScreen(ui);
        var tapAudioRow = await timeline.TapAudioTrackRowAsync(cancellationToken).ConfigureAwait(false);
        if (tapAudioRow.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(tapAudioRow.Error);
        }

        var waitOptions = await ui.WaitForScreenAsync(InstagramSelectors.Screens.TimelineAudioOptions, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitOptions.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(waitOptions.Error);
        }

        var tapVolume = await timeline.TapVolumeOptionAsync(cancellationToken).ConfigureAwait(false);
        if (tapVolume.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(tapVolume.Error);
        }

        var waitCard = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudioVolumeCard, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitCard.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(waitCard.Error);
        }

        // InstagramAudioMixer owns the whole two-card dance (music track, then the video clip's own
        // Volume option, I7-I9) since Instagram shows one slider per card, unlike YouTube's single
        // sheet with two.
        var outcome = await _audioMixer.ApplyAsync(ui, mix, cancellationToken).ConfigureAwait(false);

        var closed = await CloseTimelineAsync(ui, timeline, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(closed.Error);
        }

        return outcome;
    }

    /// <inheritdoc />
    public async Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(mix);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        var opened = await OpenPausedTimelineAsync(ui, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(opened.Error);
        }

        var timeline = new TimelineScreen(ui);
        var tapAudioRow = await timeline.TapAudioTrackRowAsync(cancellationToken).ConfigureAwait(false);
        if (tapAudioRow.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(tapAudioRow.Error);
        }

        var waitOptions = await ui.WaitForScreenAsync(InstagramSelectors.Screens.TimelineAudioOptions, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitOptions.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(waitOptions.Error);
        }

        var tapVolume = await timeline.TapVolumeOptionAsync(cancellationToken).ConfigureAwait(false);
        if (tapVolume.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(tapVolume.Error);
        }

        var waitCard = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudioVolumeCard, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitCard.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(waitCard.Error);
        }

        var musicValue = await ui.ResolveAsync(InstagramSelectors.AudioVolumeSliderValue, cancellationToken).ConfigureAwait(false);

        var tapDone = await ui.TapAsync(InstagramSelectors.AudioVolumeDoneButton, cancellationToken).ConfigureAwait(false);
        if (tapDone.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(tapDone.Error);
        }

        var closed = await CloseTimelineAsync(ui, timeline, cancellationToken).ConfigureAwait(false);
        if (closed.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(closed.Error);
        }

        if (musicValue.IsFailure)
        {
            return Result<AudioMixVerification>.Success(new AudioMixVerification.Unverifiable(musicValue.Error.Message));
        }

        // I9: the video clip's own Volume option did not open a card in the survey, so only the
        // added-music side can be confirmed by this read-only verification; the original-volume
        // figure is passed through unverified.
        var observedMusic = int.Parse(musicValue.Value.Node.Text, NumberStyles.Integer, CultureInfo.InvariantCulture);
        var observed = new AudioMix(mix.OriginalVolume, new Percentage(observedMusic));
        if (observedMusic == mix.AddedMusicVolume.Value)
        {
            return Result<AudioMixVerification>.Success(new AudioMixVerification.Verified(observed));
        }

        return Result<AudioMixVerification>.Success(new AudioMixVerification.Mismatch(
            $"Expected the added-music volume at {mix.AddedMusicVolume.Value}%, found {observedMusic}%.", observed));
    }

    /// <inheritdoc />
    public async Task<Result<MetadataOutcome>> EnterMetadataAsync(PlatformSession session, PublishMetadata metadata, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(metadata);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new EditorScreen(ui);

        var tapNext = await editor.TapNextAsync(cancellationToken).ConfigureAwait(false);
        if (tapNext.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(tapNext.Error);
        }

        var waitShare = await ui.WaitForScreenAsync(InstagramSelectors.Screens.ShareScreen, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitShare.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(waitShare.Error);
        }

        var share = new ShareScreenScreen(ui);

        // X5: dismiss the one-time "Others can now download and share your reels" sheet before
        // touching the caption field; never taps "Manage settings".
        var dismissNux = await share.DismissDownloadPrivacyNuxIfPresentAsync(cancellationToken).ConfigureAwait(false);
        if (dismissNux.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(dismissNux.Error);
        }

        var typeCaption = await share.TypeCaptionAsync(metadata.Title, cancellationToken).ConfigureAwait(false);
        if (typeCaption.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        var confirm = await share.ConfirmCaptionAsync(metadata.Title, cancellationToken).ConfigureAwait(false);
        if (confirm.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(confirm.Error);
        }

        // Compared without trailing whitespace: ConfirmCaptionAsync may have ended a closing hashtag with a space.
        var readBack = await share.ReadCaptionAsync(cancellationToken).ConfigureAwait(false);
        if (readBack.IsFailure || !string.Equals(readBack.Value.TrimEnd(), metadata.Title.TrimEnd(), StringComparison.Ordinal))
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        var audience = await SetMostRestrictiveAudienceAsync(ui, share, cancellationToken).ConfigureAwait(false);
        if (audience.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(audience.Error);
        }

        // SupportsDescription is false: Instagram's caption is a single field (docs/plan/09 §4).
        return Result<MetadataOutcome>.Success(new MetadataOutcome.Entered(readBack.Value.TrimEnd(), string.Empty, audience.Value));
    }

    /// <summary>FR-14 on Instagram: opens the share screen's "Audience" row, picks Close Friends (the most restrictive
    /// audience a reel offers; "keep it private if in doubt"), confirms the one-time notice that follows, reads the
    /// radio back, returns to the share screen and reads the row back. Returns null (not a failure) whenever the picker
    /// or either read-back does not confirm it, so the engine pauses for the user (RestrictsVisibility).</summary>
    private async Task<Result<string?>> SetMostRestrictiveAudienceAsync(UiDriver ui, ShareScreenScreen share, CancellationToken cancellationToken)
    {
        var open = await share.OpenAudienceAsync(cancellationToken).ConfigureAwait(false);
        if (open.IsFailure)
        {
            LogAudienceUnconfirmed("the Audience row was not found on the share screen");
            return Result<string?>.Success(null);
        }

        var picker = await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudiencePicker, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (picker.IsFailure)
        {
            LogAudienceUnconfirmed("the audience picker did not open");
            return Result<string?>.Success(null);
        }

        var audiencePicker = new AudiencePickerScreen(ui);
        var alreadySelected = await audiencePicker.IsCloseFriendsSelectedAsync(cancellationToken).ConfigureAwait(false);
        if (alreadySelected.IsSuccess && !alreadySelected.Value)
        {
            var tap = await audiencePicker.TapCloseFriendsAsync(cancellationToken).ConfigureAwait(false);
            if (tap.IsFailure)
            {
                return Result<string?>.Failure(tap.Error);
            }

            var after = await ui.WaitForAnyScreenAsync(
                [InstagramSelectors.Screens.AudienceCloseFriendsNux, InstagramSelectors.Screens.AudiencePicker], _screenTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (after.IsSuccess && string.Equals(after.Value.Name, InstagramSelectors.Screens.AudienceCloseFriendsNux, StringComparison.Ordinal))
            {
                var ok = await audiencePicker.ConfirmCloseFriendsNoticeAsync(cancellationToken).ConfigureAwait(false);
                if (ok.IsFailure)
                {
                    return Result<string?>.Failure(ok.Error);
                }

                await ui.WaitForScreenAsync(InstagramSelectors.Screens.AudiencePicker, _screenTimeout, cancellationToken).ConfigureAwait(false);
            }
        }

        var selected = await audiencePicker.IsCloseFriendsSelectedAsync(cancellationToken).ConfigureAwait(false);
        var back = await audiencePicker.TapBackAsync(cancellationToken).ConfigureAwait(false);
        if (back.IsFailure)
        {
            return Result<string?>.Failure(back.Error);
        }

        var returned = await ui.WaitForScreenAsync(InstagramSelectors.Screens.ShareScreen, _screenTimeout, cancellationToken).ConfigureAwait(false);
        var value = returned.IsSuccess ? await share.ReadAudienceAsync(cancellationToken).ConfigureAwait(false) : Result<string>.Failure(returned.Error);
        if (selected.IsSuccess && selected.Value && value.IsSuccess && string.Equals(value.Value, CloseFriends, StringComparison.Ordinal))
        {
            return Result<string?>.Success(CloseFriends);
        }

        LogAudienceUnconfirmed("Close Friends could not be read back");
        return Result<string?>.Success(null);
    }

    private const string CloseFriends = "Close Friends";

    private void LogAudienceUnconfirmed(string reason)
    {
        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("SetMostRestrictiveAudienceAsync: {Reason}; audience left unconfirmed.", reason);
        }
    }

    /// <inheritdoc />
    public async Task<Result<ReviewReadiness>> NavigateToReviewAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
        if (detect.IsFailure)
        {
            return Result<ReviewReadiness>.Failure(detect.Error);
        }

        if (!string.Equals(detect.Value.Name, InstagramSelectors.Screens.ShareScreen, StringComparison.Ordinal)
            || detect.Value.Confidence < ScreenMatchConfidenceThreshold)
        {
            return Result<ReviewReadiness>.Success(
                new ReviewReadiness.NotReady($"Expected '{InstagramSelectors.Screens.ShareScreen}', found '{detect.Value.Name}' ({detect.Value.Confidence:0.00})."));
        }

        // Read-only resolution of the forbidden share button, purely to confirm it is visible; never tapped.
        var shareVisible = await new ShareScreenScreen(ui).ResolveShareButtonAsync(cancellationToken).ConfigureAwait(false);
        if (shareVisible.IsFailure)
        {
            return Result<ReviewReadiness>.Success(new ReviewReadiness.NotReady("The share/\"Next\" control is not visible yet."));
        }

        return Result<ReviewReadiness>.Success(new ReviewReadiness.Ready(InstagramSelectors.Screens.ShareScreen));
    }

    /// <inheritdoc />
    public async Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // FR-13: the draft control sits next to the share button, so it is only ever tapped from the
        // confirmed review screen, and the selector resolves by id + content-desc so it can never land
        // on the share button.
        var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
        if (detect.IsFailure)
        {
            return Result<DraftOutcome>.Failure(detect.Error);
        }

        if (!string.Equals(detect.Value.Name, InstagramSelectors.Screens.ShareScreen, StringComparison.Ordinal)
            || detect.Value.Confidence < ScreenMatchConfidenceThreshold)
        {
            return Result<DraftOutcome>.Success(new DraftOutcome.Unverified(
                $"Expected the review screen '{InstagramSelectors.Screens.ShareScreen}', found '{detect.Value.Name}' ({detect.Value.Confidence:0.00})."));
        }

        var tap = await new ShareScreenScreen(ui).TapSaveDraftAsync(cancellationToken).ConfigureAwait(false);
        if (tap.IsFailure)
        {
            return Result<DraftOutcome>.Failure(tap.Error);
        }

        // No recorded fixture shows Instagram's feed/profile after saving a draft (docs/plan/09 §5.2
        // flags this "to verify on hardware"), so "left the share screen" is detected generically:
        // the share screen's own required selectors no longer resolve confidently, rather than
        // waiting for a specific named destination screen.
        var left = await WaitUntilShareScreenLeavesAsync(ui, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return left.IsSuccess
            ? Result<DraftOutcome>.Success(new DraftOutcome.Saved(left.Value))
            : Result<DraftOutcome>.Success(new DraftOutcome.Unverified("Instagram did not leave the share screen within 15 s after 'Save draft'."));
    }

    /// <inheritdoc />
    public async Task<Result<PlatformScreen>> DetectCurrentScreenAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        return await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Taps "Edit video", waits for the timeline, dismisses its one-time preview-size hint
    /// (X5) if present, and pauses the preview (X3: the timeline only dumps cleanly while paused).</summary>
    private static async Task<Result> OpenPausedTimelineAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var tapEditVideo = await new EditorScreen(ui).TapEditVideoButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapEditVideo.IsFailure)
        {
            return tapEditVideo;
        }

        var opened = await ui.WaitForAnyScreenAsync(
            [InstagramSelectors.Screens.Timeline, InstagramSelectors.Screens.TimelinePreviewSizeNux], _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.ToResult();
        }

        var timeline = new TimelineScreen(ui);
        if (string.Equals(opened.Value.Name, InstagramSelectors.Screens.TimelinePreviewSizeNux, StringComparison.Ordinal))
        {
            // The hint hides the whole timeline; once it is gone the preview plays and blocks dumps until paused.
            var gotIt = await timeline.DismissPreviewSizeNuxIfPresentAsync(cancellationToken).ConfigureAwait(false);
            if (gotIt.IsFailure)
            {
                return gotIt;
            }

            var pauseAfterHint = await timeline.PausePreviewAsync(cancellationToken).ConfigureAwait(false);
            if (pauseAfterHint.IsFailure)
            {
                return pauseAfterHint;
            }

            var waitTimeline = await ui.WaitForScreenAsync(InstagramSelectors.Screens.Timeline, _screenTimeout, cancellationToken).ConfigureAwait(false);
            return waitTimeline.ToResult();
        }

        var dismissNux = await timeline.DismissPreviewSizeNuxIfPresentAsync(cancellationToken).ConfigureAwait(false);
        if (dismissNux.IsFailure)
        {
            return dismissNux;
        }

        return await timeline.PausePreviewAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Taps "Close" and waits for the editor, the known state every timeline-opening
    /// method returns to.</summary>
    private static async Task<Result> CloseTimelineAsync(UiDriver ui, TimelineScreen timeline, CancellationToken cancellationToken)
    {
        var tapClose = await timeline.TapCloseAsync(cancellationToken).ConfigureAwait(false);
        if (tapClose.IsFailure)
        {
            return tapClose;
        }

        var waitEditor = await ui.WaitForScreenAsync(InstagramSelectors.Screens.Editor, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitEditor.ToResult();
    }

    private static async Task<Result<string>> WaitUntilShareScreenLeavesAsync(UiDriver ui, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = ui.Clock.UtcNow + timeout;
        while (true)
        {
            var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
            var stillOnShareScreen = detect.IsSuccess
                && string.Equals(detect.Value.Name, InstagramSelectors.Screens.ShareScreen, StringComparison.Ordinal)
                && detect.Value.Confidence >= ScreenMatchConfidenceThreshold;
            if (!stillOnShareScreen)
            {
                return detect.IsSuccess ? detect.Value.Name : "Unknown";
            }

            if (ui.Clock.UtcNow >= deadline)
            {
                return new Error(AutomationErrorCodes.ScreenNotReached, $"'{InstagramSelectors.Screens.ShareScreen}' was still showing after {timeout}.");
            }

            await ui.Clock.DelayAsync(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool TitlesRoughlyMatch(string observed, string expected) =>
        observed.Contains(expected, StringComparison.OrdinalIgnoreCase) || expected.Contains(observed, StringComparison.OrdinalIgnoreCase);
}
