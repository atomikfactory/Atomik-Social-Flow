using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>
/// Drives the native YouTube app through the survey's recorded path (docs/plan/07-youtube-ui-survey.md)
/// to prepare a Short and stop once the review screen (with Publish/Upload visible) is reached. Never
/// taps <c>details.uploadButton</c> — it is marked <c>forbidden</c> in the selector catalog, so
/// <see cref="UiDriver" /> would throw <see cref="ForbiddenActionException" /> before any ADB call if a
/// page object ever tried. <c>details.saveDraftButton</c> is tapped only by <see cref="SaveDraftAsync" />
/// (FR-13), from the confirmed review screen. The one exception to "never taps Upload" is
/// <see cref="ScheduleReleaseAsync" /> (FR-20, docs/plan/12), which taps it only through <see cref="UiDriver.TapAuthorizedAsync" />
/// after a schedule was read back twice.
/// </summary>
public sealed partial class YouTubeAndroidAutomation : IMobilePlatformAutomation
{
    private const string PackageName = "com.google.android.youtube";
    private static readonly TimeSpan _screenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _shortScreenTimeout = TimeSpan.FromSeconds(5);
    private const int MaxHomeRecoveryBackPresses = 5;

    /// <summary>FR-14: how long to wait after tapping "Private" before re-reading the picker's selection
    /// (docs/plan/09 §5.3).</summary>
    private static readonly TimeSpan _visibilityConfirmationDelay = TimeSpan.FromSeconds(1);

    private readonly IUiDriverFactory _uiDriverFactory;
    private readonly YouTubeSelectorCatalog _catalog;
    private readonly IYouTubeEntryStrategy _entryStrategy;
    private readonly YouTubeMusicMatcher _musicMatcher;
    private readonly YouTubeAudioMixer _audioMixer;
    private readonly ILogger<YouTubeAndroidAutomation> _logger;
    private readonly AndroidAutomationOptions _options;

    /// <summary>Creates the automation with its collaborators (all resolved through DI via
    /// <see cref="ServiceCollectionExtensions.AddYouTubeAndroid" />). <paramref name="options" />
    /// decides what to do with the edits of an interrupted session found on the way to Home; null
    /// means the defaults (never discard).</summary>
    public YouTubeAndroidAutomation(
        IUiDriverFactory uiDriverFactory,
        YouTubeSelectorCatalog catalog,
        IYouTubeEntryStrategy entryStrategy,
        YouTubeMusicMatcher musicMatcher,
        YouTubeAudioMixer audioMixer,
        ILogger<YouTubeAndroidAutomation> logger,
        AndroidAutomationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _options = options ?? new AndroidAutomationOptions();
        _uiDriverFactory = uiDriverFactory;
        _catalog = catalog;
        _entryStrategy = entryStrategy;
        _musicMatcher = musicMatcher;
        _audioMixer = audioMixer;
        _logger = logger;
    }

    /// <inheritdoc />
    public Platform Platform => Platform.YouTube;

    /// <inheritdoc />
    public PlatformCapabilities Capabilities => YouTubeCapabilities.Value;

    /// <inheritdoc />
    public async Task<Result<PlatformSession>> OpenAppAsync(DeviceInfo device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        var ui = _uiDriverFactory.Create(device.Serial, _catalog.Value);

        // UI run 2026-09-22: the phone had dozed off between runs; every dump was the lock screen and
        // the run died on 'Unknown' after a minute. Say so up front instead.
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

        var home = await WaitForHomeHandlingDiscardEditsPromptAsync(ui, _screenTimeout, cancellationToken).ConfigureAwait(false);
        for (var backPresses = 0; IsRecoverable(home) && backPresses < MaxHomeRecoveryBackPresses; backPresses++)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug("OpenAppAsync: not on Home yet; pressing Back ({Attempt}/{Max}).", backPresses + 1, MaxHomeRecoveryBackPresses);
            }

            var back = await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
            if (back.IsFailure)
            {
                return Result<PlatformSession>.Failure(back.Error);
            }

            home = await WaitForHomeHandlingDiscardEditsPromptAsync(ui, _shortScreenTimeout, cancellationToken).ConfigureAwait(false);
        }

        if (IsRecoverable(home))
        {
            home = await RestartToHomeAsync(ui, cancellationToken).ConfigureAwait(false);
        }

        return home.IsFailure
            ? Result<PlatformSession>.Failure(home.Error)
            : Result<PlatformSession>.Success(new PlatformSession(device.Serial, Platform.YouTube));
    }

    /// <summary>Last resort when Back presses could not reach Home (hardware run 2026-09-22: launched
    /// on the previous run's review screen, YouTube walked through screens the catalog does not know and
    /// finally exited to the launcher). Restarting the app discards whatever unsaved state it held, so it
    /// is only done under <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" />; otherwise
    /// the run stops with guidance, on the same path as the draft prompt.</summary>
    private async Task<Result<PlatformScreen>> RestartToHomeAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        if (!_options.DiscardExistingDraftOnEntry)
        {
            return new Error(
                AutomationErrorCodes.DraftPromptShown,
                "YouTube is on a screen the automation does not recognise and Back did not bring it to its Home tab. "
                + "On the phone, close what YouTube is showing (or swipe the app away) so it opens on Home, then run "
                + "Prepare Short again. Enable 'discard existing drafts' in settings to let the automation restart "
                + "YouTube itself in this situation.");
        }

        _logger.LogInformation("OpenAppAsync: Home not reachable with Back; force-stopping and relaunching YouTube (DiscardExistingDraftOnEntry is on).");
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

        return await WaitForHomeHandlingDiscardEditsPromptAsync(ui, _screenTimeout, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>A failed wait is worth another Back press unless it is the deliberate stop on the
    /// discard-edits sheet, which only the user (or the discard setting) may resolve.</summary>
    private static bool IsRecoverable(Result<PlatformScreen> wait) =>
        wait.IsFailure && !string.Equals(wait.Error.Code, AutomationErrorCodes.DraftPromptShown, StringComparison.Ordinal);

    /// <summary>Waits for Home, but also recognises the "Discard edits? / Save as draft / Cancel" sheet
    /// (and its camera-close sibling "Delete / Save and exit / Cancel", hardware 2026-09-22 evening)
    /// YouTube shows when Back is pressed inside the Shorts creator with unsaved edits (hardware run
    /// 2026-09-22: an interrupted earlier session left the creator open, and every Back press only
    /// re-opened that sheet, so Home was never reached and the screen stayed 'Unknown'). Pressing Back
    /// on the sheet cancels it, so it can never be escaped by the recovery loop: either the user
    /// decides on the phone (default, <see cref="AutomationErrorCodes.DraftPromptShown" /> — the same
    /// guidance path as the draft prompt), or, with
    /// <see cref="AndroidAutomationOptions.DiscardExistingDraftOnEntry" />, the edits are discarded
    /// because they are the leftovers of a run the user already abandoned.</summary>
    private async Task<Result<PlatformScreen>> WaitForHomeHandlingDiscardEditsPromptAsync(UiDriver ui, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var reached = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.Home, YouTubeSelectors.Screens.DiscardEditsPrompt, YouTubeSelectors.Screens.CameraCloseSheet],
            timeout,
            cancellationToken).ConfigureAwait(false);
        if (reached.IsFailure || string.Equals(reached.Value.Name, YouTubeSelectors.Screens.Home, StringComparison.Ordinal))
        {
            return reached;
        }

        // Two sheets share this path: "Discard edits / Save as draft / Cancel" (Back inside the editor) and
        // "Delete / Save and exit / Cancel" (closing the camera while the project still holds a clip; seen on
        // hardware 2026-09-22 right after "Discard edits"). Both offer one destructive and one saving option.
        var isCameraCloseSheet = string.Equals(reached.Value.Name, YouTubeSelectors.Screens.CameraCloseSheet, StringComparison.Ordinal);
        var destructiveOption = isCameraCloseSheet ? "Delete" : "Discard edits";
        var savingOption = isCameraCloseSheet ? "Save and exit" : "Save as draft";
        if (!_options.DiscardExistingDraftOnEntry)
        {
            return new Error(
                AutomationErrorCodes.DraftPromptShown,
                $"YouTube is asking what to do with the edits of an interrupted Shorts session ('{destructiveOption}' / '{savingOption}'). "
                + "Choose on the phone, then run Prepare Short again. Enable 'discard existing drafts' in settings to let the "
                + $"automation choose '{destructiveOption}' automatically.");
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "OpenAppAsync: discarding the edits of an interrupted Shorts session with '{Option}' (DiscardExistingDraftOnEntry is on).",
                destructiveOption);
        }
        var discard = await ui.TapAsync(
            isCameraCloseSheet ? YouTubeSelectors.CameraCloseDelete : YouTubeSelectors.DiscardEditsDiscard, cancellationToken).ConfigureAwait(false);
        if (discard.IsFailure)
        {
            return Result<PlatformScreen>.Failure(discard.Error);
        }

        // "Delete" lands on the empty camera, not on Home. Report that as a recoverable miss so the caller's
        // Back-press loop closes the camera (Back on an empty camera goes straight to Home).
        var after = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.Home, YouTubeSelectors.Screens.ShortsCamera], _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (after.IsSuccess && string.Equals(after.Value.Name, YouTubeSelectors.Screens.ShortsCamera, StringComparison.Ordinal))
        {
            return new Error(AutomationErrorCodes.ScreenNotReached, $"'{destructiveOption}' left YouTube on the empty Shorts camera; Home not reached yet.");
        }

        return after;
    }

    /// <inheritdoc />
    public Task<Result> OpenCreatorAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        return _entryStrategy.OpenCreatorAsync(ui, video, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> SelectVideoAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(video);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var gallery = new GalleryPickerScreen(ui);

        var fileName = Path.GetFileName(video.RemotePath);
        var thumbnail = await gallery.FindThumbnailAsync(fileName, cancellationToken).ConfigureAwait(false);
        if (thumbnail.IsFailure)
        {
            return thumbnail.Error.Code == AutomationErrorCodes.SelectorNotFound
                ? new Error(
                    AutomationErrorCodes.SelectorNotFound,
                    $"The transferred video '{fileName}' is not near the top of YouTube's gallery ({thumbnail.Error.Message}).")
                : thumbnail.ToResult();
        }

        var tapThumbnail = await gallery.TapThumbnailAsync(thumbnail.Value, cancellationToken).ConfigureAwait(false);
        if (tapThumbnail.IsFailure)
        {
            return tapThumbnail;
        }

        var waitSelected = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.GalleryPickerSelected, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitSelected.IsFailure)
        {
            return waitSelected.ToResult();
        }

        var tapNext = await gallery.TapNextAsync(cancellationToken).ConfigureAwait(false);
        if (tapNext.IsFailure)
        {
            return tapNext;
        }

        // The trim screen opens with the preview playing, which keeps UIAutomator from idling (survey S3), so the
        // preview is paused blindly before the screen can be detected. The second pause below is a no-op when the
        // "Play" overlay is already visible.
        var trim = new TrimScreen(ui);
        var prePause = await trim.PausePreviewAsync(cancellationToken).ConfigureAwait(false);
        if (prePause.IsFailure)
        {
            return prePause;
        }

        // Some devices skip the trim screen and open the editor straight away (Pixel 11 Pro, 21.37.42; survey S22).
        var afterNext = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.TrimScreen, YouTubeSelectors.Screens.ShortsEditor], _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (afterNext.IsFailure)
        {
            return afterNext.ToResult();
        }

        if (string.Equals(afterNext.Value.Name, YouTubeSelectors.Screens.ShortsEditor, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        var pause = await trim.PausePreviewAsync(cancellationToken).ConfigureAwait(false);
        if (pause.IsFailure)
        {
            return pause;
        }

        var tapDone = await trim.TapDoneAsync(cancellationToken).ConfigureAwait(false);
        if (tapDone.IsFailure)
        {
            return tapDone;
        }

        var waitEditor = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.ShortsEditor, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitEditor.ToResult();
    }

    /// <inheritdoc />
    public async Task<Result<MusicSelectionOutcome>> SelectMusicAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selection);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new ShortsEditorScreen(ui);

        var tapSound = await editor.TapSoundButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapSound.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapSound.Error);
        }

        var waitPicker = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.SoundPicker, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitPicker.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitPicker.Error);
        }

        var picker = new SoundPickerScreen(ui);
        var tapSearch = await picker.TapSearchFieldAsync(cancellationToken).ConfigureAwait(false);
        if (tapSearch.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapSearch.Error);
        }

        var waitSearch = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.SoundSearch, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSearch.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitSearch.Error);
        }

        var search = await picker.SearchAsync(selection.Query, cancellationToken).ConfigureAwait(false);
        if (search.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(search.Error);
        }

        var waitResults = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.SoundSearchResults, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitResults.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitResults.Error);
        }

        var rows = await picker.WaitForResultRowsAsync(_screenTimeout, cancellationToken).ConfigureAwait(false);
        if (rows.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(rows.Error);
        }

        var candidates = rows.Value.Select(r => r.Candidate).ToList();
        var match = _musicMatcher.Match(selection.Track, candidates);

        switch (match)
        {
            case MatchResult.Selected selected:
                {
                    var row = rows.Value.First(r => r.Candidate == selected.Candidate);
                    var select = await picker.SelectRowAsync(row.Node, cancellationToken).ConfigureAwait(false);
                    if (select.IsFailure)
                    {
                        return Result<MusicSelectionOutcome>.Failure(select.Error);
                    }

                    var waitAdded = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.ShortsEditorWithSound, _screenTimeout, cancellationToken)
                        .ConfigureAwait(false);
                    if (waitAdded.IsFailure)
                    {
                        return Result<MusicSelectionOutcome>.Failure(waitAdded.Error);
                    }

                    var readTitle = await editor.ReadSoundButtonTitleAsync(cancellationToken).ConfigureAwait(false);
                    var matchedLabel = readTitle.IsSuccess ? readTitle.Value : selected.Candidate.Title;
                    return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.Selected(matchedLabel, selected.Score));
                }

            case MatchResult.NotFound notFound:
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation(
                        "SelectMusicAsync: no confident match for '{Query}' among {Count} result rows; leaving the picker open for manual action. Top candidates: {Candidates}",
                        selection.Query,
                        candidates.Count,
                        string.Join(" | ", notFound.Candidates.Select(c => c.Label)));
                }

                return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.NotFound(
                    selection.Query, notFound.Candidates.Select(c => c.Label).ToList()));

            case MatchResult.Ambiguous ambiguous:
                return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.Ambiguous(ambiguous.Candidates.Select(c => c.Label).ToList()));

            default:
                throw new InvalidOperationException($"Unhandled {nameof(MatchResult)} case '{match.GetType().Name}'.");
        }
    }

    /// <inheritdoc />
    public async Task<Result<MusicVerification>> VerifyMusicSelectedAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selection);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new ShortsEditorScreen(ui);

        var read = await editor.ReadSoundButtonTitleAsync(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return Result<MusicVerification>.Success(new MusicVerification.Unverifiable("sound picker still open"));
        }

        if (string.Equals(read.Value, "Add sound", StringComparison.Ordinal))
        {
            return Result<MusicVerification>.Success(new MusicVerification.Mismatch("No sound has been added yet."));
        }

        if (TitlesRoughlyMatch(read.Value, selection.Track.Title) || TitlesRoughlyMatch(read.Value, selection.Track.DisplayName))
        {
            return Result<MusicVerification>.Success(new MusicVerification.Verified(read.Value));
        }

        return Result<MusicVerification>.Success(
            new MusicVerification.Mismatch($"Expected a title matching '{selection.Track.Title}' but found '{read.Value}'."));
    }

    /// <inheritdoc />
    public async Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(mix);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new ShortsEditorScreen(ui);

        var tapVolume = await editor.TapVolumeButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapVolume.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(tapVolume.Error);
        }

        var waitSheet = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.VolumeSheet, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSheet.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(waitSheet.Error);
        }

        var outcome = await _audioMixer.ApplyAsync(ui, mix, cancellationToken).ConfigureAwait(false);

        var sheet = new VolumeSheetScreen(ui);
        var tapDone = await sheet.TapDoneAsync(cancellationToken).ConfigureAwait(false);
        if (tapDone.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(tapDone.Error);
        }

        var waitEditor = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.ShortsEditorWithSound, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitEditor.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(waitEditor.Error);
        }

        return outcome;
    }

    /// <inheritdoc />
    public async Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(mix);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new ShortsEditorScreen(ui);

        var tapVolume = await editor.TapVolumeButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapVolume.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(tapVolume.Error);
        }

        var waitSheet = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.VolumeSheet, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSheet.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(waitSheet.Error);
        }

        var sheet = new VolumeSheetScreen(ui);
        var gains = await sheet.ReadGainsAsync(cancellationToken).ConfigureAwait(false);

        var tapDone = await sheet.TapDoneAsync(cancellationToken).ConfigureAwait(false);
        if (tapDone.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(tapDone.Error);
        }

        var waitEditor = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.ShortsEditorWithSound, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitEditor.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(waitEditor.Error);
        }

        if (gains.IsFailure)
        {
            return Result<AudioMixVerification>.Success(new AudioMixVerification.Unverifiable(gains.Error.Message));
        }

        var observed = new AudioMix(new Percentage(ParsePercent(gains.Value.OriginalGainText)), new Percentage(ParsePercent(gains.Value.MusicGainText)));
        if (observed.OriginalVolume.Value == mix.OriginalVolume.Value && observed.AddedMusicVolume.Value == mix.AddedMusicVolume.Value)
        {
            return Result<AudioMixVerification>.Success(new AudioMixVerification.Verified(observed));
        }

        return Result<AudioMixVerification>.Success(new AudioMixVerification.Mismatch(
            $"Expected {mix.OriginalVolume.Value}%/{mix.AddedMusicVolume.Value}%, found "
                + $"{observed.OriginalVolume.Value}%/{observed.AddedMusicVolume.Value}%.",
            observed));
    }

    /// <inheritdoc />
    public async Task<Result<MetadataOutcome>> EnterMetadataAsync(PlatformSession session, PublishMetadata metadata, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(metadata);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new ShortsEditorScreen(ui);

        var tapNext = await editor.TapNextAsync(cancellationToken).ConfigureAwait(false);
        if (tapNext.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(tapNext.Error);
        }

        var waitDetails = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.UploadDetails, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitDetails.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(waitDetails.Error);
        }

        var details = new UploadDetailsScreen(ui);
        var typeTitle = await details.TypeCaptionAsync(metadata.Title, cancellationToken).ConfigureAwait(false);
        if (typeTitle.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        await ui.HideKeyboardIfShownAsync(cancellationToken).ConfigureAwait(false);

        var showMore = await details.TapShowMoreIfPresentAsync(cancellationToken).ConfigureAwait(false);
        if (showMore.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(showMore.Error);
        }

        var tapDescriptionRow = await details.TapAddDescriptionRowAsync(cancellationToken).ConfigureAwait(false);
        if (tapDescriptionRow.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["description"]));
        }

        var waitDescriptionEditor = await ui
            .WaitForScreenAsync(YouTubeSelectors.Screens.DescriptionEditor, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        if (waitDescriptionEditor.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["description"]));
        }

        var descriptionEditor = new DescriptionEditorScreen(ui);
        var typeDescription = await descriptionEditor.TypeDescriptionAsync(metadata.Description, cancellationToken).ConfigureAwait(false);
        if (typeDescription.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["description"]));
        }

        await ui.HideKeyboardIfShownAsync(cancellationToken).ConfigureAwait(false);

        var tapBack = await descriptionEditor.TapBackAsync(cancellationToken).ConfigureAwait(false);
        if (tapBack.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(tapBack.Error);
        }

        var readTitleBack = await details.ReadCaptionAsync(cancellationToken).ConfigureAwait(false);
        if (readTitleBack.IsFailure || !string.Equals(readTitleBack.Value, metadata.Title, StringComparison.Ordinal))
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        // FR-14 ("keep it private if in doubt", docs/plan/09 §5.3): never a hard failure. Any miss along the
        // way — the picker never appears, the tap fails, the read-back cannot confirm Private — leaves
        // VerifiedVisibility null; MetadataEntryStep pauses for the user instead of reaching the review screen.
        var verifiedVisibility = await TryConfirmPrivateVisibilityAsync(ui, details, cancellationToken).ConfigureAwait(false);

        return Result<MetadataOutcome>.Success(new MetadataOutcome.Entered(readTitleBack.Value, metadata.Description, verifiedVisibility));
    }

    /// <summary>FR-14: opens the "Set visibility" picker from the details screen, taps "Private" and
    /// confirms the selection from a screenshot pixel read-back (the picker exposes no text or checked
    /// state, survey S20), then returns to the details screen. Private is tapped unconditionally rather
    /// than only when a first read shows something else: the tap is a no-op if Private was already
    /// selected, and this keeps the one safety-relevant check — the read-back after tapping — the sole
    /// source of truth. Returns "Private" only once every step (tap, wait, read, tap Back, wait) has
    /// succeeded; returns null on the first miss without touching anything else (in particular, a failed
    /// read-back is never followed by a Back tap, so the phone is left on the picker for the user to
    /// finish by hand).</summary>
    private static async Task<string?> TryConfirmPrivateVisibilityAsync(UiDriver ui, UploadDetailsScreen details, CancellationToken cancellationToken)
    {
        var tapVisibilityRow = await details.TapVisibilityRowAsync(cancellationToken).ConfigureAwait(false);
        if (tapVisibilityRow.IsFailure)
        {
            return null;
        }

        var waitPicker = await ui.WaitForScreenAsync(YouTubeSelectors.Screens.VisibilityPicker, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitPicker.IsFailure)
        {
            return null;
        }

        var picker = new VisibilityPickerScreen(ui);
        var tapPrivate = await picker.SelectPrivateAsync(cancellationToken).ConfigureAwait(false);
        if (tapPrivate.IsFailure)
        {
            return null;
        }

        await ui.Clock.DelayAsync(_visibilityConfirmationDelay, cancellationToken).ConfigureAwait(false);

        var selected = await picker.ReadSelectedOptionAsync(cancellationToken).ConfigureAwait(false);
        if (selected.IsFailure || !string.Equals(selected.Value, "Private", StringComparison.Ordinal))
        {
            return null;
        }

        var tapBack = await picker.TapBackAsync(cancellationToken).ConfigureAwait(false);
        if (tapBack.IsFailure)
        {
            return null;
        }

        var waitDetails = await ui
            .WaitForScreenAsync(YouTubeSelectors.Screens.UploadDetailsReadyForReview, _screenTimeout, cancellationToken)
            .ConfigureAwait(false);
        return waitDetails.IsSuccess ? selected.Value : null;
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

        if (!string.Equals(detect.Value.Name, YouTubeSelectors.Screens.UploadDetailsReadyForReview, StringComparison.Ordinal)
            || detect.Value.Confidence < 0.8)
        {
            return Result<ReviewReadiness>.Success(
                new ReviewReadiness.NotReady($"Expected '{YouTubeSelectors.Screens.UploadDetailsReadyForReview}', found '{detect.Value.Name}' ({detect.Value.Confidence:0.00})."));
        }

        // Read-only resolution of the forbidden upload button, purely to confirm it is visible; never tapped.
        var uploadVisible = await new UploadDetailsScreen(ui).ResolveUploadDetailsButtonAsync(cancellationToken).ConfigureAwait(false);
        if (uploadVisible.IsFailure)
        {
            return Result<ReviewReadiness>.Success(new ReviewReadiness.NotReady("Upload/Publish control is not visible yet."));
        }

        return Result<ReviewReadiness>.Success(new ReviewReadiness.Ready(YouTubeSelectors.Screens.UploadDetailsReadyForReview));
    }

    /// <inheritdoc />
    public async Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // FR-13: the draft control sits next to Upload Short, so it is only ever tapped from the confirmed
        // review screen, and the selector resolves by id + text so it can never land on the upload button.
        var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
        if (detect.IsFailure)
        {
            return Result<DraftOutcome>.Failure(detect.Error);
        }

        if (!string.Equals(detect.Value.Name, YouTubeSelectors.Screens.UploadDetailsReadyForReview, StringComparison.Ordinal)
            || detect.Value.Confidence < 0.8)
        {
            return Result<DraftOutcome>.Success(new DraftOutcome.Unverified(
                $"Expected the review screen '{YouTubeSelectors.Screens.UploadDetailsReadyForReview}', found '{detect.Value.Name}' ({detect.Value.Confidence:0.00})."));
        }

        var tap = await new UploadDetailsScreen(ui).TapSaveDraftAsync(cancellationToken).ConfigureAwait(false);
        if (tap.IsFailure)
        {
            return Result<DraftOutcome>.Failure(tap.Error);
        }

        // YouTube leaves the upload flow after saving; Home is expected, the empty camera is tolerated.
        var after = await ui.WaitForAnyScreenAsync(
            [YouTubeSelectors.Screens.Home, YouTubeSelectors.Screens.ShortsCamera], _screenTimeout, cancellationToken).ConfigureAwait(false);
        return after.IsSuccess
            ? Result<DraftOutcome>.Success(new DraftOutcome.Saved(after.Value.Name))
            : Result<DraftOutcome>.Success(new DraftOutcome.Unverified("YouTube did not leave the upload screen within 15 s after 'Save draft'."));
    }

    /// <inheritdoc />
    public async Task<Result<PlatformScreen>> DetectCurrentScreenAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        return await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
    }

    private static bool TitlesRoughlyMatch(string observed, string expected) =>
        observed.Contains(expected, StringComparison.OrdinalIgnoreCase) || expected.Contains(observed, StringComparison.OrdinalIgnoreCase);

    private static int ParsePercent(string text) => int.Parse(text.TrimEnd('%'), System.Globalization.CultureInfo.InvariantCulture);
}
