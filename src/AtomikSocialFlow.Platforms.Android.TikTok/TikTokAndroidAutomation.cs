using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>
/// Drives the native TikTok app through the survey's recorded path (docs/plan/09-tiktok-instagram.md
/// §3) to prepare a post and stop once the review screen (with Post visible) is reached. Never taps
/// <c>post.postButton</c>, <c>editor.yourStory</c>, <c>editor.share</c> or <c>close.sendToFriends</c> —
/// all four are marked <c>forbidden</c> in the selector catalog, so <see cref="UiDriver" /> would throw
/// <see cref="ForbiddenActionException" /> before any ADB call if a page object ever tried.
/// <c>post.draftsButton</c> is tapped only by <see cref="SaveDraftAsync" /> (FR-13), from the confirmed
/// review screen.
/// </summary>
public sealed class TikTokAndroidAutomation : IMobilePlatformAutomation
{
    private const string PackageName = "com.zhiliaoapp.musically";
    private const string ShareTargetComponent = "com.zhiliaoapp.musically/com.ss.android.ugc.aweme.share.SystemShareActivity";

    private static readonly TimeSpan _screenTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _shortScreenTimeout = TimeSpan.FromSeconds(5);

    /// <summary>T10: leaving a session is "Back from the post page, Back from the editor (twice at
    /// most), expect Home" — the automation never presses Back more than that trying to recover.</summary>
    private const int MaxHomeRecoveryBackPresses = 2;

    private static readonly IReadOnlyList<string> _soundTabOrder =
    [
        TikTokSelectors.SoundTabFavorites,
        TikTokSelectors.SoundTabRecent,
        TikTokSelectors.SoundTabForYou,
    ];

    /// <summary>Sound-search result pages the OCR fallback swipes through before giving up (§"Music
    /// matching" — the results list is scrolled up about three rows per page, up to this many pages).</summary>
    private const int MaxSearchResultPages = 3;

    /// <summary>Rows scrolled per swipe when no match is found on the current page, used only as a
    /// fallback when no row bounds were scanned to measure a real row height from.</summary>
    private const int FallbackRowHeightPx = 215;

    private const int RowsScrolledPerSwipe = 3;

    /// <summary>Bound on <see cref="LeaveMusicPickerAsync" />'s detect-then-act loop (docs/plan/11):
    /// enough for the longest expected path (e.g. VolumeSheet -&gt; Done -&gt; SoundSheet -&gt; deselect
    /// -&gt; Back -&gt; Editor is 3 actions; a keyboard-swallowed first Back on SoundSearch/
    /// SoundSearchResults adds at most one more) with headroom, without looping indefinitely against an
    /// app that never leaves its music screens.</summary>
    private const int MaxLeaveMusicPickerActions = 6;

    /// <summary>The error code <see cref="LeaveMusicPickerAsync" /> reports when the current screen is
    /// not one it knows how to leave, or when it exceeds <see cref="MaxLeaveMusicPickerActions" />
    /// without reaching the editor — in both cases without pressing anything further.</summary>
    private const string MusicExitFailedErrorCode = "Music.ExitFailed";

    private readonly IUiDriverFactory _uiDriverFactory;
    private readonly TikTokSelectorCatalog _catalog;
    private readonly TikTokMusicMatcher _musicMatcher;
    private readonly TikTokAudioMixer _audioMixer;
    private readonly IScreenTextRecognizer? _screenTextRecognizer;
    private readonly ILogger<TikTokAndroidAutomation> _logger;
    private readonly TikTokAutomationOptions _options;

    /// <summary>Creates the automation with its collaborators (all resolved through DI via
    /// <see cref="ServiceCollectionExtensions.AddTikTokAndroid" />). <paramref name="options" /> decides
    /// what to do with an interrupted session found on the way to Home; null means the defaults
    /// (never discard). <paramref name="screenTextRecognizer" /> is optional (docs/tiktok-automation.md
    /// "Music matching"): when the container has no <see cref="IScreenTextRecognizer" /> registered —
    /// true on any non-Windows build, since the only implementation today is
    /// <c>AtomikSocialFlow.Infrastructure</c>'s Windows-only OCR reader — <see cref="SelectMusicAsync" />
    /// falls back to today's behaviour (Favorites/Recent/For You tabs only, then
    /// <see cref="MusicSelectionOutcome.NotFound" />) exactly as before this class ever knew OCR existed.</summary>
    public TikTokAndroidAutomation(
        IUiDriverFactory uiDriverFactory,
        TikTokSelectorCatalog catalog,
        TikTokMusicMatcher musicMatcher,
        TikTokAudioMixer audioMixer,
        ILogger<TikTokAndroidAutomation> logger,
        TikTokAutomationOptions? options = null,
        IScreenTextRecognizer? screenTextRecognizer = null)
    {
        _options = options ?? new TikTokAutomationOptions();
        ArgumentNullException.ThrowIfNull(catalog);
        _uiDriverFactory = uiDriverFactory;
        _catalog = catalog;
        _musicMatcher = musicMatcher;
        _audioMixer = audioMixer;
        _logger = logger;
        _screenTextRecognizer = screenTextRecognizer;
    }

    /// <inheritdoc />
    public Platform Platform => Platform.TikTok;

    /// <inheritdoc />
    public PlatformCapabilities Capabilities => TikTokCapabilities.Value;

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

        var pause = await PauseFeedIfPlayingAsync(ui, cancellationToken).ConfigureAwait(false);
        if (pause.IsFailure)
        {
            return Result<PlatformSession>.Failure(pause.Error);
        }

        var home = await ui.WaitForScreenAsync(TikTokSelectors.Screens.Home, _screenTimeout, cancellationToken).ConfigureAwait(false);
        for (var backPresses = 0; home.IsFailure && backPresses < MaxHomeRecoveryBackPresses; backPresses++)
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

            home = await ui.WaitForScreenAsync(TikTokSelectors.Screens.Home, _shortScreenTimeout, cancellationToken).ConfigureAwait(false);
        }

        if (home.IsFailure)
        {
            home = await RestartToHomeAsync(ui, cancellationToken).ConfigureAwait(false);
        }

        return home.IsFailure
            ? Result<PlatformSession>.Failure(home.Error)
            : Result<PlatformSession>.Success(new PlatformSession(device.Serial, Platform.TikTok));
    }

    /// <summary>T1/T11: the feed autoplays and blocks <c>uiautomator dump</c> ("could not get idle
    /// state") until it is tapped once. Reusing <see cref="UiDriver.PausePreviewIfPresentAsync(string, string?, CancellationToken)" />
    /// with the same selector for both the preview and the "already paused" indicator: when a dump
    /// already succeeds and "Create" resolves (the bottom tab bar exists whether or not the video is
    /// playing), nothing is tapped — tapping a video that is not blocking anything would only
    /// pause/resume it needlessly. Only when the dump genuinely fails with <c>UiNotIdle</c> does the
    /// shared helper tap a derived fallback point to pause it.</summary>
    private static Task<Result> PauseFeedIfPlayingAsync(UiDriver ui, CancellationToken cancellationToken) =>
        ui.PausePreviewIfPresentAsync(TikTokSelectors.HomeTabCreate, TikTokSelectors.HomeTabCreate, cancellationToken);

    /// <summary>Last resort when Back presses could not reach Home. Restarting the app discards
    /// whatever unsaved state it held, so it is only done under
    /// <see cref="TikTokAutomationOptions.DiscardExistingDraftOnEntry" />; otherwise the run stops
    /// with guidance (T10).</summary>
    private async Task<Result<PlatformScreen>> RestartToHomeAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        if (!_options.DiscardExistingDraftOnEntry)
        {
            return new Error(
                AutomationErrorCodes.DraftPromptShown,
                "TikTok is on a screen the automation does not recognise and Back did not bring it to Home. On "
                + "the phone, close what TikTok is showing (or swipe the app away) so it opens on Home, then run "
                + "Prepare Short again. Enable 'discard existing drafts' in settings to let the automation restart "
                + "TikTok itself in this situation.");
        }

        _logger.LogInformation("OpenAppAsync: Home not reachable with Back; force-stopping and relaunching TikTok (DiscardExistingDraftOnEntry is on).");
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

        var pause = await PauseFeedIfPlayingAsync(ui, cancellationToken).ConfigureAwait(false);
        if (pause.IsFailure)
        {
            return Result<PlatformScreen>.Failure(pause.Error);
        }

        return await ui.WaitForScreenAsync(TikTokSelectors.Screens.Home, _screenTimeout, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Result> OpenCreatorAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(video);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        return OpenCreatorViaShareIntentAsync(ui, video, cancellationToken);
    }

    /// <summary>X1: TikTok's <c>SystemShareActivity</c> handles <c>ACTION_SEND</c> of <c>video/mp4</c>
    /// and lands directly in the editor with the clip loaded — the primary (and only) entry strategy,
    /// unlike YouTube's gallery-based one.</summary>
    private static async Task<Result> OpenCreatorViaShareIntentAsync(UiDriver ui, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        if (video.ContentUri is null)
        {
            return new Error(
                AutomationErrorCodes.SelectorNotFound,
                "No content URI is available for the share intent; select the video in TikTok's own gallery instead (X2).");
        }

        var launch = await ui.LaunchActivityAsync(AndroidIntent.ShareVideo(ShareTargetComponent, video.ContentUri), cancellationToken)
            .ConfigureAwait(false);
        if (launch.IsFailure)
        {
            return launch;
        }

        var wait = await ui.WaitForScreenAsync(TikTokSelectors.Screens.Editor, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return wait.ToResult();
    }

    /// <inheritdoc />
    public async Task<Result> SelectVideoAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(video);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // X1: the share intent already selects the video; this only confirms the editor is showing.
        var wait = await ui.WaitForScreenAsync(TikTokSelectors.Screens.Editor, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return wait.ToResult();
    }

    /// <inheritdoc />
    public async Task<Result<MusicSelectionOutcome>> SelectMusicAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selection);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new EditorScreen(ui);

        var tapSound = await editor.TapSoundButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapSound.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapSound.Error);
        }

        var waitSheet = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSheet, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSheet.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitSheet.Error);
        }

        var sheet = new SoundSheetScreen(ui, _logger);
        var candidatesSeen = new List<MusicCandidate>();

        // T-Q1/§6.2: try the sheet's own tabs in this order — a track the user favourited wins over an
        // incidental algorithmic recommendation elsewhere. TikTok's search *results* still render no
        // text at all (T5), but when a recognizer is available the OCR fallback below reads them from
        // a screenshot instead of giving up after the tabs.
        foreach (var tabSelector in _soundTabOrder)
        {
            var tapTab = await sheet.TapTabAsync(tabSelector, cancellationToken).ConfigureAwait(false);
            if (tapTab.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(tapTab.Error);
            }

            var rows = await sheet.ReadRowsAsync(cancellationToken).ConfigureAwait(false);
            if (rows.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(rows.Error);
            }

            var candidates = rows.Value.Select(r => r.Candidate).ToList();
            candidatesSeen.AddRange(candidates);

            var match = _musicMatcher.Match(selection.Track, candidates);
            switch (match)
            {
                case MatchResult.Selected selected:
                    return await SelectMatchedRowAsync(ui, editor, sheet, rows.Value, selected, cancellationToken).ConfigureAwait(false);

                case MatchResult.Ambiguous ambiguous:
                    // Leave the sheet open (as with NotFound below): the user decides on the phone.
                    return Result<MusicSelectionOutcome>.Success(
                        new MusicSelectionOutcome.Ambiguous(ambiguous.Candidates.Select(c => c.Label).ToList()));

                case MatchResult.NotFound:
                    continue;

                default:
                    throw new InvalidOperationException($"Unhandled {nameof(MatchResult)} case '{match.GetType().Name}'.");
            }
        }

        // The sheet's own tabs found nothing. With a recognizer available, fall back to TikTok's own
        // search — its results are still invisible to the accessibility tree (T5), but a screenshot OCR
        // pass over each row's bounded text column can read them (docs/tiktok-automation.md).
        if (_screenTextRecognizer is not null)
        {
            return await SearchSoundAsync(ui, editor, sheet, selection, candidatesSeen, cancellationToken).ConfigureAwait(false);
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "SelectMusicAsync: no confident match for '{Query}' in any sheet tab; leaving the sheet open for manual action. Rows seen: {Count}",
                selection.Query,
                candidatesSeen.Count);
        }

        return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.NotFound(
            selection.Query, candidatesSeen.Select(c => c.Label).Distinct(StringComparer.Ordinal).ToList()));
    }

    /// <summary>OCR search fallback (docs/tiktok-automation.md "Music matching"): opens the sheet's
    /// Search icon, types <paramref name="selection" />'s query, submits it, then reads each fully
    /// visible result row's text column via <see cref="_screenTextRecognizer" /> and matches it with
    /// <see cref="_musicMatcher" /> — scrolling up to <see cref="MaxSearchResultPages" /> pages
    /// (<see cref="RowsScrolledPerSwipe" /> rows per swipe) before giving up. A match taps the row's
    /// "use this sound" checkmark by raw coordinate (T5: it is <c>clickable="false"</c> at every level)
    /// and waits for the sheet to reappear before reusing the same close-and-verify tail as a tab match.</summary>
    private async Task<Result<MusicSelectionOutcome>> SearchSoundAsync(
        UiDriver ui,
        EditorScreen editor,
        SoundSheetScreen sheet,
        MusicSelection selection,
        List<MusicCandidate> candidatesSeen,
        CancellationToken cancellationToken)
    {
        var tapSearch = await sheet.TapSearchAsync(cancellationToken).ConfigureAwait(false);
        if (tapSearch.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(tapSearch.Error);
        }

        var waitSearch = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSearch, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSearch.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitSearch.Error);
        }

        var typeQuery = await ui.TypeIntoAsync(TikTokSelectors.SoundSearchEditText, selection.Query, replaceExisting: true, cancellationToken)
            .ConfigureAwait(false);
        if (typeQuery.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(typeQuery.Error);
        }

        var pressEnter = await ui.PressKeyAsync(AndroidKey.Enter, cancellationToken).ConfigureAwait(false);
        if (pressEnter.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(pressEnter.Error);
        }

        var waitResults = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSearchResults, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitResults.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitResults.Error);
        }

        for (var page = 0; page < MaxSearchResultPages; page++)
        {
            var dump = await ui.DumpAsync(cancellationToken).ConfigureAwait(false);
            if (dump.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(dump.Error);
            }

            var screenshot = await ui.CaptureRawScreenshotAsync(cancellationToken).ConfigureAwait(false);
            if (screenshot.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(screenshot.Error);
            }

            var rows = TikTokSoundSearchRowScanner.ScanVisibleRows(dump.Value);
            var ocrRows = new List<(TikTokSoundSearchRowRegion Region, MusicCandidate Candidate)>();
            foreach (var row in rows)
            {
                var recognize = await _screenTextRecognizer!
                    .RecognizeAsync(screenshot.Value, row.TextColumnBounds, row.MaskBounds, cancellationToken)
                    .ConfigureAwait(false);
                if (recognize.IsFailure)
                {
                    if (_logger.IsEnabled(LogLevel.Debug))
                    {
                        _logger.LogDebug("SearchSoundAsync: OCR failed for a row ({Error}); skipping it.", recognize.Error.Code);
                    }

                    continue;
                }

                var candidate = TikTokSoundSearchResultRow.Parse(recognize.Value);
                if (candidate is null)
                {
                    continue;
                }

                ocrRows.Add((row, candidate));
                candidatesSeen.Add(candidate);
            }

            var match = _musicMatcher.Match(selection.Track, ocrRows.Select(r => r.Candidate).ToList());
            switch (match)
            {
                case MatchResult.Selected selected:
                    var target = ocrRows.First(r => r.Candidate == selected.Candidate).Region;
                    var tapCheck = await ui.TapPointAsync(target.CheckBounds.Center, cancellationToken).ConfigureAwait(false);
                    if (tapCheck.IsFailure)
                    {
                        return Result<MusicSelectionOutcome>.Failure(tapCheck.Error);
                    }

                    var waitSheetAgain = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSheet, _screenTimeout, cancellationToken)
                        .ConfigureAwait(false);
                    if (waitSheetAgain.IsFailure)
                    {
                        return Result<MusicSelectionOutcome>.Failure(waitSheetAgain.Error);
                    }

                    return await CloseSoundSheetAndReportSelectedAsync(
                        ui, editor, selected.Candidate.Title, selected.Score, cancellationToken).ConfigureAwait(false);

                case MatchResult.Ambiguous ambiguous:
                    return Result<MusicSelectionOutcome>.Success(
                        new MusicSelectionOutcome.Ambiguous(ambiguous.Candidates.Select(c => c.Label).ToList()));

                case MatchResult.NotFound:
                    if (page < MaxSearchResultPages - 1)
                    {
                        var swipe = await SwipeResultsListUpAsync(ui, screenshot.Value, rows, cancellationToken).ConfigureAwait(false);
                        if (swipe.IsFailure)
                        {
                            return Result<MusicSelectionOutcome>.Failure(swipe.Error);
                        }
                    }

                    continue;

                default:
                    throw new InvalidOperationException($"Unhandled {nameof(MatchResult)} case '{match.GetType().Name}'.");
            }
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation(
                "SearchSoundAsync: no confident OCR match for '{Query}' after {Pages} page(s); leaving the search screen open for manual action. Rows seen: {Count}",
                selection.Query,
                MaxSearchResultPages,
                candidatesSeen.Count);
        }

        return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.NotFound(
            selection.Query, candidatesSeen.Select(c => c.Label).Distinct(StringComparer.Ordinal).ToList()));
    }

    /// <summary>Swipes the results list up by about <see cref="RowsScrolledPerSwipe" /> rows, using
    /// whichever row height was actually scanned (falling back to <see cref="FallbackRowHeightPx" />
    /// when no row was visible to measure).</summary>
    private static Task<Result> SwipeResultsListUpAsync(
        UiDriver ui, RawScreenshot screenshot, IReadOnlyList<TikTokSoundSearchRowRegion> rows, CancellationToken cancellationToken)
    {
        var rowHeight = rows.Count > 0 ? rows[0].RowBounds.Height : FallbackRowHeightPx;
        var midX = screenshot.Width / 2;
        var fromY = (int)(screenshot.Height * 0.8);
        var toY = Math.Max(0, fromY - (rowHeight * RowsScrolledPerSwipe));
        return ui.DragAsync(new UiPoint(midX, fromY), new UiPoint(midX, toY), TimeSpan.FromMilliseconds(300), cancellationToken);
    }

    /// <summary>Closes the sound sheet (Back) and confirms the selection the same way regardless of
    /// whether the match came from a tab (<see cref="SelectMatchedRowAsync" />) or the OCR search
    /// fallback (<see cref="SearchSoundAsync" />): wait for <c>EditorWithSound</c>, then read the sound
    /// button's title back (falling back to <paramref name="fallbackLabel" /> if that read fails).</summary>
    private static async Task<Result<MusicSelectionOutcome>> CloseSoundSheetAndReportSelectedAsync(
        UiDriver ui, EditorScreen editor, string fallbackLabel, double score, CancellationToken cancellationToken)
    {
        // §3.2 step 5: "SoundSheet -> Back" — closes the sheet without opening Volume (a separate
        // ConfigureAudioMixAsync call reopens it later, since TikTok has no volume control outside it).
        var closeSheet = await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        if (closeSheet.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(closeSheet.Error);
        }

        var waitEditor = await ui.WaitForScreenAsync(TikTokSelectors.Screens.EditorWithSound, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitEditor.IsFailure)
        {
            return Result<MusicSelectionOutcome>.Failure(waitEditor.Error);
        }

        var readTitle = await editor.ReadSoundButtonTitleAsync(cancellationToken).ConfigureAwait(false);
        var matchedLabel = readTitle.IsSuccess ? readTitle.Value : fallbackLabel;
        return Result<MusicSelectionOutcome>.Success(new MusicSelectionOutcome.Selected(matchedLabel, score));
    }

    private static async Task<Result<MusicSelectionOutcome>> SelectMatchedRowAsync(
        UiDriver ui,
        EditorScreen editor,
        SoundSheetScreen sheet,
        IReadOnlyList<TikTokSoundSheetRow> rows,
        MatchResult.Selected selected,
        CancellationToken cancellationToken)
    {
        var targetRow = rows.First(r => r.Candidate == selected.Candidate);

        // T6: the sheet may already show a *different* sound selected; never assume "no sound" on
        // entry. Tapping toggles a row, so the wrong one must be deselected before the right one is
        // selected (and if the target is already the one selected, neither tap is needed).
        var wronglySelected = rows.FirstOrDefault(r => r.IsSelected && r.Node != targetRow.Node);
        if (wronglySelected is not null)
        {
            var deselect = await sheet.TapRowAsync(wronglySelected.Node, cancellationToken).ConfigureAwait(false);
            if (deselect.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(deselect.Error);
            }
        }

        if (!targetRow.IsSelected)
        {
            var select = await sheet.TapRowAsync(targetRow.Node, cancellationToken).ConfigureAwait(false);
            if (select.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(select.Error);
            }
        }

        return await CloseSoundSheetAndReportSelectedAsync(ui, editor, selected.Candidate.Title, selected.Score, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<MusicVerification>> VerifyMusicSelectedAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(selection);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new EditorScreen(ui);

        var read = await editor.ReadSoundButtonTitleAsync(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return Result<MusicVerification>.Success(new MusicVerification.Unverifiable("sound sheet still open"));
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
    /// <remarks>docs/plan/11-music-failure-continues.md: called by the engine only after music
    /// selection failed. Detects the current screen before every action and never presses Back on
    /// <c>Editor</c>/<c>EditorWithSound</c> (that would leave the creation flow entirely):
    /// <list type="bullet">
    /// <item><c>Editor</c> ("Add sound" showing) -&gt; <see cref="MusicPickerExit.BackInEditor" />,
    /// no action taken.</item>
    /// <item><c>SoundSheet</c> -&gt; if a row already shows selected (<see cref="TikTokSoundSheetRow.IsSelected" />,
    /// M3: TikTok can auto-select a row like "Drive" just from opening the sheet), tap it once to
    /// deselect (T6: tapping toggles); otherwise press Back.</item>
    /// <item><c>SoundSearch</c>/<c>SoundSearchResults</c> -&gt; Back (the first Back on either may only
    /// hide the keyboard; the screen is re-detected before the next action either way).</item>
    /// <item><c>VolumeSheet</c> -&gt; tap "Done".</item>
    /// <item><c>EditorWithSound</c> -&gt; reopen the sound sheet via the sound button, once; if the
    /// sound is still attached the next time <c>EditorWithSound</c> is detected, report
    /// <see cref="MusicPickerExit.BackInEditorWithSound" /> with the sound button's current title.</item>
    /// <item>Anything else (an unrecognised screen, or <see cref="MaxLeaveMusicPickerActions" />
    /// exceeded) -&gt; a failure, without pressing anything further.</item>
    /// </list>
    /// </remarks>
    public async Task<Result<MusicPickerExit>> LeaveMusicPickerAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);
        var editor = new EditorScreen(ui);
        var sheet = new SoundSheetScreen(ui, _logger);
        var volumeSheet = new VolumeSheetScreen(ui);
        var reopenedEditorWithSoundOnce = false;

        // M3 follow-up (unverified on 47.1.3: a deselect tap may only toggle the sheet's preview, not
        // the real selection): true only right after this loop tapped a row on SoundSheet to deselect
        // it, so a *consecutive* SoundSheet detection that still reads the row selected presses Back
        // instead of tapping again (which would just toggle it back on and loop until the action bound
        // fails the run). Reset on any other screen, so a fresh sheet visit (e.g. after
        // EditorWithSound's "reopen once") always gets its own single deselect attempt.
        var justDeselectedOnSoundSheet = false;

        for (var action = 1; action <= MaxLeaveMusicPickerActions; action++)
        {
            var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
            if (detect.IsFailure)
            {
                return Result<MusicPickerExit>.Failure(detect.Error);
            }

            var screen = detect.Value.Name;
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    "LeaveMusicPickerAsync: detected '{Screen}' ({Confidence:0.00}) before action {Action}/{Max}.",
                    screen, detect.Value.Confidence, action, MaxLeaveMusicPickerActions);
            }

            if (!string.Equals(screen, TikTokSelectors.Screens.SoundSheet, StringComparison.Ordinal))
            {
                justDeselectedOnSoundSheet = false;
            }

            if (string.Equals(screen, TikTokSelectors.Screens.Editor, StringComparison.Ordinal))
            {
                return Result<MusicPickerExit>.Success(new MusicPickerExit.BackInEditor());
            }

            if (string.Equals(screen, TikTokSelectors.Screens.EditorWithSound, StringComparison.Ordinal))
            {
                if (reopenedEditorWithSoundOnce)
                {
                    var title = await editor.ReadSoundButtonTitleAsync(cancellationToken).ConfigureAwait(false);
                    if (title.IsFailure)
                    {
                        return Result<MusicPickerExit>.Failure(title.Error);
                    }

                    return Result<MusicPickerExit>.Success(new MusicPickerExit.BackInEditorWithSound(title.Value));
                }

                reopenedEditorWithSoundOnce = true;
                var tapSound = await editor.TapSoundButtonAsync(cancellationToken).ConfigureAwait(false);
                if (tapSound.IsFailure)
                {
                    return Result<MusicPickerExit>.Failure(tapSound.Error);
                }

                continue;
            }

            if (string.Equals(screen, TikTokSelectors.Screens.SoundSheet, StringComparison.Ordinal))
            {
                var rows = await sheet.ReadRowsAsync(cancellationToken).ConfigureAwait(false);
                if (rows.IsFailure)
                {
                    return Result<MusicPickerExit>.Failure(rows.Error);
                }

                var selectedRow = rows.Value.FirstOrDefault(r => r.IsSelected);
                Result next;
                if (selectedRow is not null && !justDeselectedOnSoundSheet)
                {
                    next = await sheet.TapRowAsync(selectedRow.Node, cancellationToken).ConfigureAwait(false);
                    justDeselectedOnSoundSheet = true;
                }
                else
                {
                    next = await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
                    justDeselectedOnSoundSheet = false;
                }

                if (next.IsFailure)
                {
                    return Result<MusicPickerExit>.Failure(next.Error);
                }

                continue;
            }

            if (string.Equals(screen, TikTokSelectors.Screens.SoundSearch, StringComparison.Ordinal)
                || string.Equals(screen, TikTokSelectors.Screens.SoundSearchResults, StringComparison.Ordinal))
            {
                var back = await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
                if (back.IsFailure)
                {
                    return Result<MusicPickerExit>.Failure(back.Error);
                }

                continue;
            }

            if (string.Equals(screen, TikTokSelectors.Screens.VolumeSheet, StringComparison.Ordinal))
            {
                var tapDone = await volumeSheet.TapDoneAsync(cancellationToken).ConfigureAwait(false);
                if (tapDone.IsFailure)
                {
                    return Result<MusicPickerExit>.Failure(tapDone.Error);
                }

                continue;
            }

            return new Error(
                MusicExitFailedErrorCode,
                $"LeaveMusicPickerAsync does not know how to leave screen '{screen}' ({detect.Value.Confidence:0.00}); nothing was pressed.");
        }

        return new Error(
            MusicExitFailedErrorCode,
            $"LeaveMusicPickerAsync did not reach the editor within {MaxLeaveMusicPickerActions} actions.");
    }

    /// <inheritdoc />
    public async Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(mix);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        var openVolumeSheet = await OpenVolumeSheetAsync(ui, cancellationToken).ConfigureAwait(false);
        if (openVolumeSheet.IsFailure)
        {
            return Result<AudioMixOutcome>.Failure(openVolumeSheet.Error);
        }

        var outcome = await _audioMixer.ApplyAsync(ui, mix, cancellationToken).ConfigureAwait(false);

        var closeVolumeSheet = await CloseVolumeSheetAsync(ui, cancellationToken).ConfigureAwait(false);
        return closeVolumeSheet.IsFailure ? Result<AudioMixOutcome>.Failure(closeVolumeSheet.Error) : outcome;
    }

    /// <inheritdoc />
    public async Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(mix);
        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        var openVolumeSheet = await OpenVolumeSheetAsync(ui, cancellationToken).ConfigureAwait(false);
        if (openVolumeSheet.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(openVolumeSheet.Error);
        }

        var original = await TikTokAudioMixer.ReadBackAsync(ui, TikTokSelectors.VolumeOriginalSlider, cancellationToken).ConfigureAwait(false);
        var music = original.IsSuccess
            ? await TikTokAudioMixer.ReadBackAsync(ui, TikTokSelectors.VolumeMusicSlider, cancellationToken).ConfigureAwait(false)
            : Result<int?>.Failure(original.Error);

        var closeVolumeSheet = await CloseVolumeSheetAsync(ui, cancellationToken).ConfigureAwait(false);
        if (closeVolumeSheet.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(closeVolumeSheet.Error);
        }

        if (original.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(original.Error);
        }

        if (music.IsFailure)
        {
            return Result<AudioMixVerification>.Failure(music.Error);
        }

        if (original.Value is not { } observedOriginal || music.Value is not { } observedMusic)
        {
            return Result<AudioMixVerification>.Success(
                new AudioMixVerification.Unverifiable("Could not read the slider thumb positions back from a screenshot (T7)."));
        }

        var observed = new AudioMix(new Percentage(observedOriginal), new Percentage(observedMusic));
        if (observedOriginal == mix.OriginalVolume.Value && observedMusic == mix.AddedMusicVolume.Value)
        {
            return Result<AudioMixVerification>.Success(new AudioMixVerification.Verified(observed));
        }

        return Result<AudioMixVerification>.Success(new AudioMixVerification.Mismatch(
            $"Expected {mix.OriginalVolume.Value}%/{mix.AddedMusicVolume.Value}%, scanned {observedOriginal}%/{observedMusic}%.",
            observed));
    }

    /// <summary>Reopens the volume sheet from <c>EditorWithSound</c>: tap the sound button (reopening
    /// the sound sheet with the current sound still selected), then tap "Volume". TikTok exposes no
    /// volume control anywhere outside the sound sheet, unlike YouTube's dedicated editor button.</summary>
    private async Task<Result> OpenVolumeSheetAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var editor = new EditorScreen(ui);
        var tapSound = await editor.TapSoundButtonAsync(cancellationToken).ConfigureAwait(false);
        if (tapSound.IsFailure)
        {
            return tapSound;
        }

        var waitSheet = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSheet, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSheet.IsFailure)
        {
            return waitSheet.ToResult();
        }

        var sheet = new SoundSheetScreen(ui, _logger);
        var tapVolume = await sheet.TapVolumeAsync(cancellationToken).ConfigureAwait(false);
        if (tapVolume.IsFailure)
        {
            return tapVolume;
        }

        var waitVolumeSheet = await ui.WaitForScreenAsync(TikTokSelectors.Screens.VolumeSheet, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitVolumeSheet.ToResult();
    }

    /// <summary>Taps "Done" (closing the volume sheet back to the sound sheet), then Back (closing the
    /// sound sheet back to <c>EditorWithSound</c>) — the mirror image of <see cref="OpenVolumeSheetAsync" />.</summary>
    private static async Task<Result> CloseVolumeSheetAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var volumeSheet = new VolumeSheetScreen(ui);
        var tapDone = await volumeSheet.TapDoneAsync(cancellationToken).ConfigureAwait(false);
        if (tapDone.IsFailure)
        {
            return tapDone;
        }

        var waitSoundSheet = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSheet, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitSoundSheet.IsFailure)
        {
            return waitSoundSheet.ToResult();
        }

        var back = await ui.PressKeyAsync(AndroidKey.Back, cancellationToken).ConfigureAwait(false);
        if (back.IsFailure)
        {
            return back;
        }

        var waitEditor = await ui.WaitForScreenAsync(TikTokSelectors.Screens.EditorWithSound, _screenTimeout, cancellationToken).ConfigureAwait(false);
        return waitEditor.ToResult();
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

        var waitPostPage = await ui.WaitForScreenAsync(TikTokSelectors.Screens.PostPage, _screenTimeout, cancellationToken).ConfigureAwait(false);
        if (waitPostPage.IsFailure)
        {
            return Result<MetadataOutcome>.Failure(waitPostPage.Error);
        }

        var post = new PostPageScreen(ui);

        // TikTok has one description field (SupportsDescription is false); the whole caption travels
        // as metadata.Title.
        var typeCaption = await post.TypeCaptionAsync(metadata.Title, cancellationToken).ConfigureAwait(false);
        if (typeCaption.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        var closeSuggestions = await post.CloseTagSuggestionsAsync(metadata.Title, cancellationToken).ConfigureAwait(false);
        if (closeSuggestions.IsFailure)
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        await ui.HideKeyboardIfShownAsync(cancellationToken).ConfigureAwait(false);

        // 2026-09-28 user decision: skip "Who can view this post" for TikTok — the post stays at
        // whatever audience TikTok already shows (its own default, "Everyone"), unlike YouTube
        // (Private) and Instagram (Close Friends), which still restrict visibility. The row is read
        // back read-only (one resolve, no tap) purely for logging/reporting; a miss is not a failure —
        // TikTokCapabilities.RestrictsVisibility is now false, so the engine no longer gates readiness
        // on this value either way.
        var visibilityForLogging = await ReadVisibilityForLoggingAsync(post, cancellationToken).ConfigureAwait(false);

        // Compared without trailing whitespace: CloseTagSuggestionsAsync may have added one space.
        var readCaptionBack = await post.ReadCaptionAsync(cancellationToken).ConfigureAwait(false);
        if (readCaptionBack.IsFailure || !string.Equals(NormalizeCaption(readCaptionBack.Value), NormalizeCaption(metadata.Title), StringComparison.Ordinal))
        {
            return Result<MetadataOutcome>.Success(new MetadataOutcome.PartiallyEntered(["title"]));
        }

        return Result<MetadataOutcome>.Success(new MetadataOutcome.Entered(NormalizeCaption(readCaptionBack.Value), string.Empty, visibilityForLogging));
    }

    private static string NormalizeCaption(string caption) => caption.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').TrimEnd();

    /// <summary>Reads the visibility row's current audience back purely for logging/reporting — never
    /// taps it, never opens "Who can view this post" (2026-09-28: TikTok no longer restricts
    /// visibility, unlike YouTube/Instagram). A resolution miss returns null rather than failing the
    /// whole metadata step, since this value is now informational only.</summary>
    private async Task<string?> ReadVisibilityForLoggingAsync(PostPageScreen post, CancellationToken cancellationToken)
    {
        var readVisibility = await post.ReadVisibilityDescriptionAsync(cancellationToken).ConfigureAwait(false);
        if (readVisibility.IsFailure)
        {
            if (_logger.IsEnabled(LogLevel.Debug))
            {
                _logger.LogDebug(
                    "ReadVisibilityForLoggingAsync: 'post.visibilityRow' did not resolve ({Error}); leaving it unreported.",
                    readVisibility.Error.Code);
            }

            return null;
        }

        return ExtractAudienceLabel(readVisibility.Value);
    }

    /// <summary>Strips the fixed " can view this post" suffix off a visibility row's content
    /// description (e.g. "Everyone can view this post" -&gt; "Everyone"), or returns it verbatim when
    /// the suffix is not there (a future TikTok copy change should surface as the row's own text
    /// rather than silently disappear).</summary>
    private static string ExtractAudienceLabel(string contentDescription)
    {
        const string suffix = " can view this post";
        return contentDescription.EndsWith(suffix, StringComparison.Ordinal)
            ? contentDescription[..^suffix.Length]
            : contentDescription;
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

        // No recorded fixture shows a distinctly-named "PostPageReadyForReview" state (the caption and
        // visibility both change on top of the same PostPage layout the sheet opened from); readiness
        // is therefore composed here from the generic PostPage screen plus two direct, read-only checks
        // — Post visible, caption non-empty — rather than a dedicated catalog screen.
        if (!string.Equals(detect.Value.Name, TikTokSelectors.Screens.PostPage, StringComparison.Ordinal) || detect.Value.Confidence < 0.8)
        {
            return Result<ReviewReadiness>.Success(
                new ReviewReadiness.NotReady($"Expected '{TikTokSelectors.Screens.PostPage}', found '{detect.Value.Name}' ({detect.Value.Confidence:0.00})."));
        }

        var post = new PostPageScreen(ui);

        var postVisible = await post.ResolvePostButtonAsync(cancellationToken).ConfigureAwait(false);
        if (postVisible.IsFailure)
        {
            return Result<ReviewReadiness>.Success(new ReviewReadiness.NotReady("Post control is not visible yet."));
        }

        var caption = await post.ReadCaptionAsync(cancellationToken).ConfigureAwait(false);
        if (caption.IsFailure || string.Equals(caption.Value, "Add description...", StringComparison.Ordinal))
        {
            return Result<ReviewReadiness>.Success(new ReviewReadiness.NotReady("The description has not been entered yet."));
        }

        return Result<ReviewReadiness>.Success(new ReviewReadiness.Ready(TikTokSelectors.Screens.PostPage));
    }

    /// <inheritdoc />
    public async Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (!Capabilities.SupportsDrafts)
        {
            return Result<DraftOutcome>.Success(new DraftOutcome.Unsupported());
        }

        var ui = _uiDriverFactory.Create(session.DeviceSerial, _catalog.Value);

        // FR-13: the draft control sits next to Post, so it is only ever tapped from the confirmed
        // review screen, and the selector resolves by exact text so it can never land on Post.
        var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
        if (detect.IsFailure)
        {
            return Result<DraftOutcome>.Failure(detect.Error);
        }

        if (!string.Equals(detect.Value.Name, TikTokSelectors.Screens.PostPage, StringComparison.Ordinal) || detect.Value.Confidence < 0.8)
        {
            return Result<DraftOutcome>.Success(new DraftOutcome.Unverified(
                $"Expected the review screen '{TikTokSelectors.Screens.PostPage}', found '{detect.Value.Name}' ({detect.Value.Confidence:0.00})."));
        }

        var tap = await new PostPageScreen(ui).TapDraftsAsync(cancellationToken).ConfigureAwait(false);
        if (tap.IsFailure)
        {
            return Result<DraftOutcome>.Failure(tap.Error);
        }

        // No fixture recorded what TikTok shows right after "Drafts" (T9/§5.2 expects Profile, with a
        // "Drafts" tile, but that screen was never captured), so success is detected generically: any
        // screen other than the post page means TikTok left its creation flow.
        var after = await WaitUntilLeftPostPageAsync(ui, cancellationToken).ConfigureAwait(false);
        return after.IsSuccess
            ? Result<DraftOutcome>.Success(new DraftOutcome.Saved(after.Value.Name))
            : Result<DraftOutcome>.Success(new DraftOutcome.Unverified("TikTok did not leave the post page within 15 s after 'Drafts'."));
    }

    private static async Task<Result<PlatformScreen>> WaitUntilLeftPostPageAsync(UiDriver ui, CancellationToken cancellationToken)
    {
        var deadline = ui.Clock.UtcNow + _screenTimeout;
        while (true)
        {
            var detect = await ui.DetectScreenAsync(cancellationToken).ConfigureAwait(false);
            if (detect.IsSuccess
                && !string.Equals(detect.Value.Name, TikTokSelectors.Screens.PostPage, StringComparison.Ordinal)
                && !string.Equals(detect.Value.Name, TikTokSelectors.Screens.PostPageTyped, StringComparison.Ordinal))
            {
                return detect;
            }

            if (ui.Clock.UtcNow >= deadline)
            {
                return detect.IsSuccess ? detect : Result<PlatformScreen>.Failure(detect.Error);
            }

            await ui.Clock.DelayAsync(TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
        }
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
}
