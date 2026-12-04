using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

public sealed class InstagramAndroidAutomationTests
{
    private const string Serial = "ABCDEF01234567";
    private const string TransparentModalActivity = "com.instagram.android/com.instagram.modal.TransparentModalActivity";
    private const string ModalActivity = "com.instagram.android/com.instagram.modal.ModalActivity";

    /// <summary>The main feed's activity as recorded on the Pixel 11 Pro (Instagram 448.0.0.52.84, 2026-09-23); the
    /// earlier guess "InstagramMainActivity" never matched a real phone.</summary>
    private const string MainActivity = "com.instagram.android/.activity.MainTabActivity";

    private static string FixturePath(string screen) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "instagram", "447.0.0.55.81", screen, "hierarchy.xml");

    private static UiHierarchy Fixture(string screen) => FixtureLoader.LoadHierarchy(FixturePath(screen));

    private static UiHierarchy Fixture(string appVersion, string screen) =>
        FixtureLoader.LoadHierarchy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "instagram", appVersion, screen, "hierarchy.xml"));

    /// <summary>The real main feed (recorded on the Pixel 11 Pro, third-party names redacted): the tab bar with its
    /// Home tab is what <see cref="InstagramSelectors.Screens.Home" /> requires.</summary>
    private static UiHierarchy HomeHierarchy() => FixtureLoader.LoadHierarchy(
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "instagram", "448.0.0.52.84", "Home", "hierarchy.xml"));

    private static InstagramAndroidAutomation BuildAutomation(FakeAdbClient adb, FakeClock? clock = null, AndroidAutomationOptions? options = null)
    {
        var catalog = new InstagramSelectorCatalog(InstagramSelectorCatalogLoader.Load().Value);
        var uiDriverFactory = new UiDriverFactory(adb, clock ?? new FakeClock(), NullLoggerFactory.Instance);
        return new InstagramAndroidAutomation(
            uiDriverFactory,
            catalog,
            new InstagramMusicMatcher(),
            new InstagramAudioMixer(),
            NullLogger<InstagramAndroidAutomation>.Instance,
            options ?? new AndroidAutomationOptions());
    }

    private static DeviceVideoReference Video() =>
        new("/sdcard/Movies/AtomikSocialFlow/asf-test-clip.mp4", "1000028976", "content://media/external/video/media/1000028976", 5250019);

    private static DeviceInfo Device() => new(Serial, "Pixel 8", "Google", "17", 37, DeviceState.Device, "1");

    // LeaveMusicPickerAsync (docs/plan/11): no recorded fixture shows the timeline with no audio track at all
    // (every recorded "Timeline" fixture already has "Congratz" attached, per the survey's own recording order),
    // so a minimal synthetic hierarchy stands in for it, the same idiom InstagramAudioMixerTests uses for
    // states the survey never captured.
    private static UiHierarchy Hierarchy(params UiNode[] topLevelChildren)
    {
        var root = new UiNode(0, "hierarchy", string.Empty, string.Empty, string.Empty, string.Empty, default, false, true, false, false, false, false, false, topLevelChildren);
        return new UiHierarchy(root, 0, rawXml: "<hierarchy/>");
    }

    private static UiNode Node(
        string resourceId = "", string text = "", string contentDesc = "", string className = "android.widget.TextView", UiBounds? bounds = null) =>
        new(0, className, "com.instagram.android", resourceId, text, contentDesc, bounds ?? new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []);

    /// <summary>The timeline's own required selectors (container/Close/Next) plus "Play" (already paused), and
    /// deliberately no <c>timeline.audioTrackRow</c> node: nothing was ever added.</summary>
    private static UiHierarchy TimelineWithoutAudioHierarchy() => Hierarchy(
        Node(resourceId: "stacked_timeline_container", className: "android.widget.FrameLayout", bounds: new UiBounds(0, 0, 1080, 2400)),
        Node(contentDesc: "Close", bounds: new UiBounds(0, 0, 100, 60)),
        Node(contentDesc: "Next", bounds: new UiBounds(980, 0, 1080, 60)),
        Node(contentDesc: "Play", bounds: new UiBounds(490, 1000, 590, 1100)));

    /// <summary>Same as <see cref="TimelineWithoutAudioHierarchy" />, plus an audio-track row whose content
    /// description matches <c>timeline.audioTrackRow</c> (<c>contentDescRegex: "^Audio Track"</c>) but whose
    /// own text is blank — the one case <see cref="InstagramSelectors.TimelineAudioTrackRow" /> can resolve
    /// without a readable label.</summary>
    private static UiHierarchy TimelineWithAudioHierarchy(string text) => Hierarchy(
        Node(resourceId: "stacked_timeline_container", className: "android.widget.FrameLayout", bounds: new UiBounds(0, 0, 1080, 2400)),
        Node(contentDesc: "Close", bounds: new UiBounds(0, 0, 100, 60)),
        Node(contentDesc: "Next", bounds: new UiBounds(980, 0, 1080, 60)),
        Node(contentDesc: "Play", bounds: new UiBounds(490, 1000, 590, 1100)),
        Node(text: text, contentDesc: "Audio Track \n Something", bounds: new UiBounds(0, 2000, 1080, 2100)));

    [Fact]
    public async Task OpenAppAsync_AlreadyOnHome_SucceedsWithNoRecoveryNeeded()
    {
        var adb = new FakeAdbClient { CurrentActivity = MainActivity };
        adb.EnqueueHierarchy(HomeHierarchy());
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.DeviceSerial.ShouldBe(Serial);
        result.Value.Platform.ShouldBe(Platform.Instagram);
        adb.LaunchedIntents.ShouldHaveSingleItem();
        adb.LaunchedIntents[0].StringExtras![AndroidIntent.PackageExtraKey].ShouldBe("com.instagram.android");
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_LeftoverShareScreen_ByDefault_RecoversThroughEditorAndStopsAtSaveDraftPromptWithGuidance()
    {
        // I12: leaving the share screen with Back returns to the editor; I11: leaving the editor with
        // Cancel shows the "Save draft?" sheet. Without the discard option, the loop stops there.
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueActivity(ModalActivity); // the leftover share screen's own activity; everything after defaults to TransparentModalActivity
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // initial detection: ShareScreen
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after Back: Editor
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving cancel_button
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet")); // detection after tapping Cancel: SaveDraftSheet
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        result.Error.Message.ShouldContain("Start over");
        result.Error.Message.ShouldContain("Save draft");
        result.Error.Message.ShouldContain("Keep editing");

        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
        adb.Taps.Count.ShouldBe(1); // only the editor's Cancel button; never a tap on the sheet
        var editor = Fixture("Editor");
        var cancelButton = editor.AllNodes().Single(n => n.ShortResourceId == "cancel_button");
        var nextButton = editor.AllNodes().Single(n => n.ShortResourceId == "clips_right_action_button");
        cancelButton.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Cancel' {cancelButton.Bounds}");
        nextButton.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Next'");
    }

    [Fact]
    public async Task OpenAppAsync_LeftoverAudiencePicker_BacksOutThroughTheShareScreenAndStopsAtSaveDraftPromptWithGuidance()
    {
        // A run interrupted while FR-14 had the Audience picker open (Pixel 11 Pro, 448): Back returns to the share
        // screen, from where the usual I12/I11 path applies.
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueActivity(ModalActivity, ModalActivity); // the picker's and the share screen's own detections
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePicker")); // initial detection: AudiencePicker
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // detection after Back: ShareScreen
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after Back: Editor
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving cancel_button
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet")); // detection after tapping Cancel: SaveDraftSheet
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        adb.PressedKeys.ShouldBe([AndroidKey.Back, AndroidKey.Back]);
        adb.Taps.Count.ShouldBe(1); // only the editor's Cancel
    }

    [Fact]
    public async Task OpenAppAsync_SaveDraftSheetShowing_ByDefault_StopsWithGuidanceAndIsNeverEscapedByBackPresses()
    {
        // Mirrors YouTube's DiscardEditsPrompt: Back only cancels this kind of sheet, so it must never
        // be pressed while trying to recover, and by default nothing on it is tapped either.
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        result.Error.Message.ShouldContain("Start over");
        result.Error.Message.ShouldContain("Save draft");
        result.Error.Message.ShouldContain("Keep editing");
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_SaveDraftSheetShowing_WithDiscardOption_TapsStartOverThenBackToHomeAndReachesHome()
    {
        var adb = new FakeAdbClient { CurrentActivity = MainActivity };
        adb.EnqueueActivity(TransparentModalActivity, TransparentModalActivity); // SaveDraftSheet's and GalleryPicker's own detections
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet")); // initial detection
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet")); // TapAsync's own dump, resolving "Start over"
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // detection after tapping "Start over"
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // TapAsync's own dump, resolving "Back to Home"
        adb.EnqueueHierarchy(HomeHierarchy()); // detection after tapping "Back to Home"
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(2); // "Start over", then "Back to Home"
        adb.PressedKeys.ShouldBeEmpty();

        var sheet = Fixture("SaveDraftSheet");
        var startOverRow = sheet.AllNodes().Single(n => n.Text == "Start over");
        var saveDraftRow = sheet.AllNodes().Single(n => n.Text == "Save draft");
        startOverRow.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Start over' {startOverRow.Bounds}");
        saveDraftRow.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Save draft'");

        var gallery = Fixture("GalleryPicker");
        var backToHome = gallery.AllNodes().Single(n => n.ShortResourceId == "gallery_cancel_button");
        backToHome.Bounds.Contains(adb.Taps[1]).ShouldBeTrue($"tapped {adb.Taps[1]}, expected inside 'Back to Home' {backToHome.Bounds}");
    }

    [Fact]
    public async Task OpenAppAsync_LeftoverTimeline_ByDefault_RecoversThroughEditorAndStopsAtSaveDraftPromptWithGuidance()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Timeline")); // initial detection
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after tapping "Close"
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving cancel_button
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet")); // detection after tapping Cancel
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.Count.ShouldBe(2); // "Close", then "Cancel"; never a tap on the sheet

        var timeline = Fixture("Timeline");
        var closeButton = timeline.AllNodes().Single(n => n.ContentDescription == "Close");
        var nextButton = timeline.AllNodes().Single(n => n.ContentDescription == "Next");
        closeButton.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Close' {closeButton.Bounds}");
        nextButton.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Next'");
    }

    [Fact]
    public async Task OpenAppAsync_LeftoverAudioBrowser_PressesBackThenRecoversThroughEditorToSaveDraftPrompt()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("AudioBrowser")); // initial detection
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after Back
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving cancel_button
        adb.EnqueueHierarchy(Fixture("SaveDraftSheet")); // detection after tapping Cancel
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
        adb.Taps.Count.ShouldBe(1);
    }

    [Fact]
    public async Task OpenAppAsync_LeftoverGalleryPicker_TapsBackToHomeAndReachesHome()
    {
        var adb = new FakeAdbClient { CurrentActivity = MainActivity };
        adb.EnqueueActivity(TransparentModalActivity); // the leftover gallery picker's own activity
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // initial detection
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // TapAsync's own dump, resolving "Back to Home"
        adb.EnqueueHierarchy(HomeHierarchy()); // detection after tapping "Back to Home"
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(1);
        adb.PressedKeys.ShouldBeEmpty();
    }

    /// <summary>Dumps consumed while none of the recovery loop's known screens is ever reached: the
    /// 15 s wait (500 ms poll interval = 30 rounds, plus the one final dump taken exactly at the
    /// deadline before <c>WaitForAnyScreenAsync</c> gives up) = 31 dumps.</summary>
    private const int DumpsUntilRecoveryGivesUp = 31;

    [Fact]
    public async Task OpenAppAsync_NoKnownScreenEverAppears_ByDefault_StopsWithGuidanceInsteadOfKillingTheApp()
    {
        // TimelineAudioOptions requires timeline.container (Home's own forbidden list) and none of the
        // other recovery screens' required selectors, so it scores 0 on every one of them: a stand-in
        // for "Instagram is showing something the catalog does not recognise as any known state".
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        var unknown = Fixture("TimelineAudioOptions");
        for (var i = 0; i < DumpsUntilRecoveryGivesUp; i++)
        {
            adb.EnqueueHierarchy(unknown);
        }

        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        result.Error.Message.ShouldContain("Home");
        adb.CallLog.ShouldNotContain(c => c.Operation == "ExecuteShellAsync" && c.Detail.Contains("force-stop", StringComparison.Ordinal));
        adb.LaunchedIntents.Count.ShouldBe(1);
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_NoKnownScreenEverAppears_WithDiscardOption_ForceStopsAndRelaunchesInstagram()
    {
        var adb = new FakeAdbClient { CurrentActivity = MainActivity };
        var unknown = Fixture("TimelineAudioOptions");
        for (var i = 0; i < DumpsUntilRecoveryGivesUp; i++)
        {
            adb.EnqueueHierarchy(unknown);
        }

        adb.EnqueueHierarchy(HomeHierarchy()); // first detection after the cold relaunch
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.CallLog.ShouldContain(c => c.Operation == "ExecuteShellAsync" && c.Detail.Contains("force-stop", StringComparison.Ordinal));
        adb.LaunchedIntents.Count.ShouldBe(2);
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_PhoneLocked_StopsWithDeviceLockedBeforeTouchingAnything()
    {
        var adb = new FakeAdbClient
        {
            ShellResponder = command => command.ToString().Contains("dumpsys window", StringComparison.Ordinal)
                ? new ShellResult(0, "  KeyguardShowing=true\n", string.Empty, TimeSpan.Zero)
                : new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero),
        };
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DeviceLocked);
        adb.LaunchedIntents.ShouldBeEmpty();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenCreatorAsync_HappyPath_SendsShareIntentAndWaitsForEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.Instagram), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.LaunchedIntents.ShouldHaveSingleItem();
        var intent = adb.LaunchedIntents[0];
        intent.Component.ShouldBe("com.instagram.android/com.instagram.share.handleractivity.ReelShareHandlerActivity");
        intent.Action.ShouldBe("android.intent.action.SEND");
        intent.UriExtras!["android.intent.extra.STREAM"].ShouldBe(Video().ContentUri);
        intent.GrantReadUriPermission.ShouldBeTrue();
    }

    [Fact]
    public async Task OpenCreatorAsync_VideoWithNoContentUri_ThrowsArgumentException()
    {
        var adb = new FakeAdbClient();
        var automation = BuildAutomation(adb);
        var videoWithoutUri = new DeviceVideoReference("/sdcard/x.mp4", MediaStoreId: null, ContentUri: null, SizeBytes: 100);

        await Should.ThrowAsync<ArgumentException>(
            () => automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.Instagram), videoWithoutUri, CancellationToken.None));

        adb.LaunchedIntents.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectVideoAsync_EditorShowsThePreview_Succeeds()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.SelectVideoAsync(new PlatformSession(Serial, Platform.Instagram), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
    }

    [Fact]
    public async Task SelectMusicAsync_HappyPath_MatchesFirstSearchResultAndAddsIt()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor")); // tap "Add audio"
        adb.EnqueueHierarchy(Fixture("AudioBrowser")); // wait AudioBrowser
        adb.EnqueueHierarchy(Fixture("AudioBrowser")); // TypeIntoAsync: tap the search field
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // TypeIntoAsync: read back the typed query
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // wait AudioSearchResults
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // resolve the results container / parse rows
        adb.EnqueueHierarchy(Fixture("AudioPreviewBar")); // wait AudioPreviewBar
        adb.EnqueueHierarchy(Fixture("AudioPreviewBar")); // read the preview bar's "Select track" label
        adb.EnqueueHierarchy(Fixture("AudioPreviewBar")); // tap the preview bar's "Select track" arrow
        adb.EnqueueHierarchy(Fixture("AudioTrimmer")); // wait AudioTrimmer
        adb.EnqueueHierarchy(Fixture("AudioTrimmer")); // read song_title
        adb.EnqueueHierarchy(Fixture("AudioTrimmer")); // read track_artist
        adb.EnqueueHierarchy(Fixture("AudioTrimmer")); // tap "Done"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // wait Editor
        var automation = BuildAutomation(adb);

        // The recorded AudioSearchResults fixture's typed query is "atomik circus Congratz" and its
        // first row is exactly "Congratz" by "atomik circus" (docs/plan/09-tiktok-instagram.md I2-I3).
        var track = new MusicTrack("t-congratz", artist: "atomik circus", title: "Congratz");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "atomik circus Congratz");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.Instagram), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var selected = result.Value.ShouldBeOfType<MusicSelectionOutcome.Selected>();
        selected.MatchedLabel.ShouldBe("Congratz by atomik circus");

        // Add audio, search field, result row, preview-bar arrow, Done: exactly those 5 taps.
        adb.Taps.Count.ShouldBe(5);
    }

    [Fact]
    public async Task SelectMusicAsync_NoConfidentMatch_LeavesPickerOpenAndTapsNoRowOrArrow()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor")); // tap "Add audio"
        adb.EnqueueHierarchy(Fixture("AudioBrowser")); // wait AudioBrowser
        adb.EnqueueHierarchy(Fixture("AudioBrowser")); // tap the search field
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // read back the typed query
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // wait AudioSearchResults
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // resolve the results container / parse rows
        var automation = BuildAutomation(adb);

        // Query and Title both match the fixture's recorded typed text so the read-back verification
        // still passes; the artist is unrelated to every recorded "circus" row, so nothing matches
        // confidently and the retry-with-title-only path (I3) is not exercised by a second fixture.
        var track = new MusicTrack("t-unrelated", artist: "Totally Unrelated Artist", title: "atomik circus Congratz");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "atomik circus Congratz");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.Instagram), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var notFound = result.Value.ShouldBeOfType<MusicSelectionOutcome.NotFound>();
        notFound.Candidates.ShouldNotBeEmpty();

        // Add audio, search field: exactly those 2 taps, nothing more (no row, no preview-bar arrow).
        adb.Taps.Count.ShouldBe(2);
    }

    [Fact]
    public async Task VerifyMusicSelectedAsync_TimelineShowsTheAddedTrack_ReturnsVerified()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // tap "Edit video"
        adb.EnqueueHierarchy(Fixture("Timeline")); // wait Timeline
        adb.EnqueueHierarchy(Fixture("Timeline")); // dismiss the preview-size NUX if present (absent here)
        adb.EnqueueHierarchy(Fixture("Timeline")); // pause the preview (already paused: "Play" is showing)
        adb.EnqueueHierarchy(Fixture("Timeline")); // read the audio-track row
        adb.EnqueueHierarchy(Fixture("Timeline")); // tap "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // wait Editor
        var automation = BuildAutomation(adb);

        var track = new MusicTrack("t-congratz", artist: "atomik circus", title: "Congratz");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic);

        var result = await automation.VerifyMusicSelectedAsync(new PlatformSession(Serial, Platform.Instagram), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var verified = result.Value.ShouldBeOfType<MusicVerification.Verified>();
        verified.MatchedLabel.ShouldContain("Congratz");
        adb.Taps.Count.ShouldBe(2); // "Edit video" and "Close"; the pause check found it already paused
    }

    [Fact]
    public async Task VerifyMusicSelectedAsync_PreviewSizeHintCoversTheTimeline_TapsGotItThenReadsTheTrack()
    {
        // Pixel 11 Pro, Instagram 448.0.0.52.84 (2026-09-23): the first timeline of the account opened under a
        // full-window "Swipe up or down to adjust preview size. / Got it" hint, whose dump holds nothing else, so
        // waiting for 'Timeline' timed out.
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // tap "Edit video"
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "TimelinePreviewSizeNux")); // wait Timeline or the hint
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "TimelinePreviewSizeNux")); // resolve and tap "Got it"
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "Timeline")); // pause the preview (already paused: "Play")
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "Timeline")); // wait Timeline
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "Timeline")); // read the audio-track row
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "Timeline")); // tap "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // wait Editor
        var automation = BuildAutomation(adb);

        var selection = MusicSelection.Create(new MusicTrack("t-skyline", artist: "atomik circus", title: "Skyline"), MusicSelectionMode.Automatic);

        var result = await automation.VerifyMusicSelectedAsync(new PlatformSession(Serial, Platform.Instagram), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicVerification.Verified>().MatchedLabel.ShouldContain("Skyline");
        adb.Taps.Count.ShouldBe(3); // "Edit video", "Got it", "Close"
    }

    // LeaveMusicPickerAsync (docs/plan/11): called by the engine only after a music-selection *failure*, to
    // return Instagram to the editor the caption step starts from without stopping the whole run.

    [Fact]
    public async Task LeaveMusicPickerAsync_AlreadyOnEditorWithNoAudioAttached_ReturnsBackInEditorWithoutPressingBack()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor")); // initial detection: Editor
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // wait Timeline (or the preview-size hint)
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // dismiss the preview-size NUX if present (absent)
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // pause the preview (already paused: "Play")
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // read the audio-track row: none present
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after tapping "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();
        adb.PressedKeys.ShouldBeEmpty(); // never Back on the editor
        adb.Taps.Count.ShouldBe(2); // "Edit video", then "Close"
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_FromAudioSearchResultsWithKeyboardUp_PressesBackTwiceThenReturnsBackInEditor()
    {
        // A first Back on AudioSearchResults may only hide the keyboard (I2/I3); the same screen is detected
        // again, and a second Back is what actually leaves the picker.
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // initial detection
        adb.EnqueueHierarchy(Fixture("AudioSearchResults")); // detection after the first Back (only hid the keyboard)
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after the second Back
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // wait Timeline
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // pause the preview (already paused)
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // read the audio-track row: none present
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after tapping "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();
        adb.PressedKeys.ShouldBe([AndroidKey.Back, AndroidKey.Back]);
        adb.Taps.Count.ShouldBe(2); // "Edit video", then "Close"; never the search field or a result row
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_FromAudioTrimmer_LeavesByBackNeverTappingDoneThenReturnsBackInEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("AudioTrimmer")); // initial detection
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after Back
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // wait Timeline
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // pause the preview (already paused)
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // read the audio-track row: none present
        adb.EnqueueHierarchy(TimelineWithoutAudioHierarchy()); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after tapping "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
        adb.Taps.Count.ShouldBe(2); // "Edit video", then "Close"; never the trimmer's "Done"
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_EditorWithAudioLeftOver_ReturnsBackInEditorWithSoundNamingTheTrack()
    {
        // A track got attached anyway (e.g. SelectMusicAsync's own "Done" tap succeeded but the following wait for
        // the editor then failed): the editor shows no difference (I5), so this reads the timeline the same way
        // VerifyMusicSelectedAsync does, and reports the track back rather than tapping into its own
        // Delete/Volume/Fade/Beats/Replace menu, whose post-tap screen no fixture ever recorded.
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor")); // initial detection: Editor (EditorWithAudio detects the same, I5)
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(Fixture("Timeline")); // wait Timeline: the audio track is still attached (Congratz)
        adb.EnqueueHierarchy(Fixture("Timeline")); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(Fixture("Timeline")); // pause the preview (already paused)
        adb.EnqueueHierarchy(Fixture("Timeline")); // read the audio-track row: "Congratz   atomik circus"
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close": still has the track
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldContain("Congratz");
        withSound.SoundLabel.ShouldContain("muted");
        adb.PressedKeys.ShouldBeEmpty(); // never Back on the editor
        adb.Taps.Count.ShouldBe(2); // "Edit video", "Close"; never the audio row's own Delete/Volume menu
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_AudioTrackRowTextIsBlank_ReportsUnknownAudio()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor")); // initial detection
        adb.EnqueueHierarchy(Fixture("Editor")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(TimelineWithAudioHierarchy(text: "   ")); // wait Timeline
        adb.EnqueueHierarchy(TimelineWithAudioHierarchy(text: "   ")); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(TimelineWithAudioHierarchy(text: "   ")); // pause the preview (already paused)
        adb.EnqueueHierarchy(TimelineWithAudioHierarchy(text: "   ")); // read the audio-track row: blank text
        adb.EnqueueHierarchy(TimelineWithAudioHierarchy(text: "   ")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("Editor")); // detection after tapping "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldBe("unknown audio");
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_UnrecognisedScreen_FailsImmediatelyWithoutPressingAnything()
    {
        var adb = new FakeAdbClient { CurrentActivity = ModalActivity };
        // ShareScreen is not one of the screens this loop recognises (Editor, a music-picker screen, or one of
        // the timeline/options/volume screens); it stands in for "Instagram is showing something else entirely".
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped"));
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Music.ExitFailed");
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_NeverReachesTheEditor_FailsAfterTheBoundedNumberOfBackPresses()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        for (var i = 0; i < 7; i++)
        {
            adb.EnqueueHierarchy(Fixture("AudioBrowser")); // never progresses past the browser
        }

        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Music.ExitFailed");
        adb.PressedKeys.Count.ShouldBe(6); // the bound (docs/plan/11: "≤ 6 actions")
        adb.PressedKeys.ShouldAllBe(key => key == AndroidKey.Back);
        adb.Taps.ShouldBeEmpty();
    }

    // Follow-up (docs/plan/11): the engine also calls LeaveMusicPickerAsync when VerifyMusicSelectedAsync (or
    // ConfigureAudioMixAsync/VerifyAudioMixAsync) fails after a manual-action pause, and those open the timeline
    // themselves — so Timeline, TimelineAudioOptions and AudioVolumeCard must be recognised and left safely too,
    // never by tapping Delete/Volume/Fade/Beats/Replace or "Done" (which could change or attach audio).

    [Fact]
    public async Task LeaveMusicPickerAsync_FromTimelineWithAudioStillAttached_ClosesTheTimelineThenReturnsBackInEditorWithSound()
    {
        // e.g. VerifyMusicSelectedAsync itself failed while the timeline was already open (docs/plan/11's own
        // trigger): TimelineScreen.TapCloseAsync is the same safe exit OpenAppAsync's own recovery loop uses for
        // a leftover Timeline (never a hardware Back, whose effect here is unconfirmed).
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Timeline")); // initial detection: Timeline (Congratz still attached)
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close": Editor
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(Fixture("Timeline")); // wait Timeline (re-opened by the editor's own audio check)
        adb.EnqueueHierarchy(Fixture("Timeline")); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(Fixture("Timeline")); // pause the preview (already paused)
        adb.EnqueueHierarchy(Fixture("Timeline")); // read the audio-track row: "Congratz   atomik circus"
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldContain("Congratz");
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.Count.ShouldBe(3); // "Close" (leaving the leftover Timeline), then "Edit video" and "Close" again
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_FromTimelineAudioOptions_TapsBackNeverDeleteOrVolumeThenReachesEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("TimelineAudioOptions")); // initial detection
        adb.EnqueueHierarchy(Fixture("TimelineAudioOptions")); // TapAsync's own dump, resolving "Back"
        adb.EnqueueHierarchy(Fixture("Timeline")); // detection after "Back": base Timeline (InstagramAudioMixer.UnmuteVideoTrackAsync taps this same "Back" and then reads Timeline-only controls straight away)
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close": Editor
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(Fixture("Timeline")); // wait Timeline
        adb.EnqueueHierarchy(Fixture("Timeline")); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(Fixture("Timeline")); // pause the preview (already paused)
        adb.EnqueueHierarchy(Fixture("Timeline")); // read the audio-track row
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldContain("Congratz");
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.Count.ShouldBe(4); // "Back" (options menu), "Close", "Edit video", "Close" again

        var options = Fixture("TimelineAudioOptions");
        var back = options.AllNodes().Single(n => n.ContentDescription == "Back");
        var delete = options.AllNodes().Single(n => n.Text == "Delete");
        var volume = options.AllNodes().Single(n => n.Text == "Volume");
        back.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Back' {back.Bounds}");
        delete.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the first tap landed on 'Delete'");
        volume.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the first tap landed on 'Volume'");
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_FromAudioVolumeCard_TapsCancelNeverDoneThenReachesEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        var card = Fixture("AudioVolumeCard"); // Congratz/atomik circus, slider value "100"
        adb.EnqueueHierarchy(card); // initial detection
        adb.EnqueueHierarchy(card); // TapAsync's own dump, resolving "Cancel"
        adb.EnqueueHierarchy(Fixture("Timeline")); // detection after "Cancel": base Timeline (mirrors ConfigureAudioMixAsync, which taps "Close" straight after the card's own "Done" with no intermediate options-menu screen)
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close": Editor
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // TapAsync's own dump, resolving "Edit video"
        adb.EnqueueHierarchy(Fixture("Timeline")); // wait Timeline
        adb.EnqueueHierarchy(Fixture("Timeline")); // dismiss the preview-size NUX (absent)
        adb.EnqueueHierarchy(Fixture("Timeline")); // pause the preview (already paused)
        adb.EnqueueHierarchy(Fixture("Timeline")); // read the audio-track row
        adb.EnqueueHierarchy(Fixture("Timeline")); // TapAsync's own dump, resolving "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // detection after "Close"
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldContain("Congratz");
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.Count.ShouldBe(4); // "Cancel", "Close", "Edit video", "Close" again

        var cancelButton = card.AllNodes().Single(n => n.ShortResourceId == "stacked_timeline_bottom_sheet_left_button");
        var doneButton = card.AllNodes().Single(n => n.ShortResourceId == "stacked_timeline_bottom_sheet_done_button");
        cancelButton.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Cancel' {cancelButton.Bounds}");
        doneButton.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the first tap landed on 'Done'");
    }

    [Fact]
    public async Task ConfigureAudioMixAsync_BothSlidersAlreadyAtTarget_AppliesAndReturnsToTheEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        var audioVolumeCard = Fixture("AudioVolumeCard"); // Congratz/atomik circus, slider value "100"

        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // tap "Edit video"
        adb.EnqueueHierarchy(Fixture("Timeline")); // wait Timeline
        adb.EnqueueHierarchy(Fixture("Timeline")); // dismiss the preview-size NUX if present (absent)
        adb.EnqueueHierarchy(Fixture("Timeline")); // pause the preview (already paused)
        adb.EnqueueHierarchy(Fixture("Timeline")); // tap the audio-track row
        adb.EnqueueHierarchy(Fixture("TimelineAudioOptions")); // wait TimelineAudioOptions
        adb.EnqueueHierarchy(Fixture("TimelineAudioOptions")); // tap "Volume"
        adb.EnqueueHierarchy(audioVolumeCard); // wait AudioVolumeCard
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: music slider initial read (100%, already matches target)
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: tap "Done"
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: tap "Video Clip" (present in the same recorded dump)
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: tap "Volume" (the video clip's own option)
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: wait for the (re-used) volume card
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: original slider initial read (100%, already matches)
        adb.EnqueueHierarchy(audioVolumeCard); // mixer: tap "Done" again
        adb.EnqueueHierarchy(Fixture("Timeline")); // tap "Close"
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // wait Editor
        var automation = BuildAutomation(adb);

        var mix = new AudioMix(new Percentage(100), new Percentage(100));

        var result = await automation.ConfigureAudioMixAsync(new PlatformSession(Serial, Platform.Instagram), mix, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var applied = result.Value.ShouldBeOfType<AudioMixOutcome.Applied>();
        applied.VerifiedMix.OriginalVolume.Value.ShouldBe(100);
        applied.VerifiedMix.AddedMusicVolume.Value.ShouldBe(100);
        adb.Swipes.ShouldBeEmpty(); // both sliders were already at their targets
    }

    [Fact]
    public async Task EnterMetadataAsync_HappyPath_DismissesTheNuxSheetEntersTheCaptionAndSetsCloseFriends()
    {
        var adb = new FakeAdbClient { CurrentActivity = ModalActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // tap "Next"
        adb.EnqueueHierarchy(Fixture("ShareScreen")); // wait ShareScreen (the download-privacy NUX is showing, I1/X5)
        adb.EnqueueHierarchy(Fixture("ShareScreen")); // resolve+tap "Continue" on that sheet
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // TypeIntoAsync: tap the caption field
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // TypeIntoAsync: read the caption back
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // resolve+tap the action bar's "OK" (caption editing)
        adb.EnqueueHierarchy(Fixture("ShareScreen")); // caption editing ended: no "OK" any more
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // final caption read-back
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // FR-14: the Audience row is already on screen here; tap it
        EnqueueCloseFriendsPicker(adb);
        var automation = BuildAutomation(adb);

        // Matches exactly what the recorded ShareScreenTyped fixture reads back.
        var metadata = PublishMetadata.Create("ASF survey - do not share #test", null, InstagramCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.Instagram), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var entered = result.Value.ShouldBeOfType<MetadataOutcome.Entered>();
        entered.VerifiedTitle.ShouldBe(metadata.Title);
        entered.VerifiedDescription.ShouldBe(string.Empty);
        entered.VerifiedVisibility.ShouldBe("Close Friends");
        adb.TypedText.ShouldBe([metadata.Title, " "]); // the caption ends in "#test": a space closes the tag suggestions

        // Next, the NUX's "Continue", the caption field, "OK", the Audience row, the Close Friends radio, the notice's
        // "OK", Back. share.shareButton (forbidden) is never resolved for a tap here, and UiDriver.TapAsync would have
        // thrown ForbiddenActionException before any ADB call if a page object had tried.
        adb.Taps.Count.ShouldBe(8);
        var picker = Fixture("448.0.0.52.84", "AudiencePicker");
        var radio = picker.AllNodes().Single(n => n.ShortResourceId == "close_friends_toggle")
            .DescendantsAndSelf().Single(n => n.ShortResourceId == "igds_textcell_radio");
        adb.Taps.ShouldContain(radio.Bounds.Center); // the radio itself, never the row's "Add people" link
    }

    [Fact]
    public async Task EnterMetadataAsync_Pixel11_ScrollsToTheAudienceRowBelowTheFoldAndSetsCloseFriends()
    {
        // Pixel 11 Pro, Instagram 448 (2026-09-23): the caption is edited in place (keyboard up, "OK" in the action bar;
        // Back only hides the keyboard, which comes back) and the Audience row sits below the fold.
        var adb = new FakeAdbClient { CurrentActivity = ModalActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithAudio")); // tap "Next"
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // wait ShareScreen
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // no download-privacy NUX this time
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // TypeIntoAsync: tap the caption field
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreenCaptionEditing")); // TypeIntoAsync: read the caption back
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreenCaptionEditing")); // resolve+tap "OK"
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // caption editing ended: no "OK" any more
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // final caption read-back
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // Audience row not visible yet
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreen")); // resolve the scroll view and swipe it
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreenScrolled")); // the Audience row is visible: tap it
        EnqueueCloseFriendsPicker(adb);
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create("ASF fixture caption #shorts", null, InstagramCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.Instagram), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MetadataOutcome.Entered>().VerifiedVisibility.ShouldBe("Close Friends");
        adb.PressedKeys.ShouldNotContain(AndroidKey.Back); // "OK" closes caption editing; Back would only hide the keyboard

        // Pixel 11 Pro (2026-09-23): with the caption ending in a hashtag, Instagram's suggestion dropdown was open and the
        // tap on "OK" only dismissed it. The space that ends the tag must come before the "OK" tap.
        adb.TypedText.ShouldBe([metadata.Title, " "]);
        var space = adb.CallLog.FindLastIndex(c => c.Operation == nameof(IAdbClient.SendTextAsync));
        var okTap = adb.CallLog.FindIndex(space, c => c.Operation == nameof(IAdbClient.SendTapAsync));
        okTap.ShouldBeGreaterThan(space);
        adb.Swipes.ShouldHaveSingleItem();
        adb.Swipes[0].End.Y.ShouldBeLessThan(adb.Swipes[0].Start.Y); // scrolls the content up
    }

    /// <summary>The recorded Pixel 11 picker sequence: Everyone selected, tap Close Friends, the one-time notice, OK,
    /// Close Friends selected, Back, the share screen reading "Audience: Close Friends".</summary>
    private static void EnqueueCloseFriendsPicker(FakeAdbClient adb)
    {
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePicker")); // wait AudiencePicker
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePicker")); // Close Friends not selected yet
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePicker")); // resolve its radio and tap it
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudienceCloseFriendsNux")); // the notice (or the picker)
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudienceCloseFriendsNux")); // tap its "OK"
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePickerCloseFriends")); // wait AudiencePicker
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePickerCloseFriends")); // read the radio back: checked
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "AudiencePickerCloseFriends")); // tap Back
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreenCloseFriends")); // wait ShareScreen
        adb.EnqueueHierarchy(Fixture("448.0.0.52.84", "ShareScreenCloseFriends")); // read "Audience: Close Friends"
    }

    [Fact]
    public async Task NavigateToReviewAsync_ShareScreenWithShareButtonVisible_ReturnsReadyAndTapsNothing()
    {
        var adb = new FakeAdbClient { CurrentActivity = ModalActivity };
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped"));
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped"));
        var automation = BuildAutomation(adb);

        var result = await automation.NavigateToReviewAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var ready = result.Value.ShouldBeOfType<ReviewReadiness.Ready>();
        ready.ScreenName.ShouldBe(InstagramSelectors.Screens.ShareScreen);

        // The whole point of this step: it must never tap the share/"Next" control.
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task NavigateToReviewAsync_StillOnTheEditor_ReturnsNotReady()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithAudio"));
        var automation = BuildAutomation(adb);

        var result = await automation.NavigateToReviewAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<ReviewReadiness.NotReady>();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveDraftAsync_OnReviewScreen_TapsSaveDraftNotShareAndReportsSavedOnceTheShareScreenIsGone()
    {
        var adb = new FakeAdbClient { CurrentActivity = ModalActivity };
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // detect the review screen
        adb.EnqueueHierarchy(Fixture("ShareScreenTyped")); // resolve "Save draft" for the tap
        adb.EnqueueHierarchy(FixtureLoader.LoadHierarchy(FixturePath("Editor"))); // the share screen is gone (generic detection, no recorded destination fixture — see report)
        var automation = BuildAutomation(adb);

        var result = await automation.SaveDraftAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<DraftOutcome.Saved>();
        adb.Taps.Count.ShouldBe(1);

        var review = Fixture("ShareScreenTyped");
        var saveDraft = review.AllNodes().Single(n => n.ShortResourceId == "save_draft_button");
        var share = review.AllNodes().Single(n => n.ShortResourceId == "share_button");
        saveDraft.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Save draft' {saveDraft.Bounds}");
        share.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on the share/\"Next\" control");
    }

    [Fact]
    public async Task SaveDraftAsync_NotOnReviewScreen_ReturnsUnverifiedAndTapsNothing()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithAudio"));
        var automation = BuildAutomation(adb);

        var result = await automation.SaveDraftAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<DraftOutcome.Unverified>();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task DetectCurrentScreenAsync_OnTheEditor_DetectsEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = TransparentModalActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.DetectCurrentScreenAsync(new PlatformSession(Serial, Platform.Instagram), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Name.ShouldBe(InstagramSelectors.Screens.Editor);
        result.Value.Confidence.ShouldBeGreaterThanOrEqualTo(0.8);
    }
}
