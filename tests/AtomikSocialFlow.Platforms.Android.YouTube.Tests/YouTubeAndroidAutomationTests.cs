using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

public sealed class YouTubeAndroidAutomationTests
{
    private const string Serial = "ABCDEF01234567";
    private const string HomeActivity = "com.google.android.youtube/.app.honeycomb.Shell$HomeActivity";
    private const string CreationModesActivity =
        "com.google.android.youtube/com.google.android.apps.youtube.app.extensions.creationmodes.main.CreationModesActivity";
    private const string UploadActivity =
        "com.google.android.youtube/com.google.android.apps.youtube.app.extensions.upload.UploadActivity";

    private static string FixturePath(string screen) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube", "21.37.42", screen, "hierarchy.xml");

    private static UiHierarchy Fixture(string screen) => FixtureLoader.LoadHierarchy(FixturePath(screen));

    private static YouTubeAndroidAutomation BuildAutomation(FakeAdbClient adb, FakeClock? clock = null, AndroidAutomationOptions? options = null)
    {
        var catalog = new YouTubeSelectorCatalog(YouTubeSelectorCatalogLoader.Load().Value);
        var uiDriverFactory = new UiDriverFactory(adb, clock ?? new FakeClock(), NullLoggerFactory.Instance);
        var effectiveOptions = options ?? new AndroidAutomationOptions();
        return new YouTubeAndroidAutomation(
            uiDriverFactory,
            catalog,
            new CreateButtonEntryStrategy(effectiveOptions),
            new YouTubeMusicMatcher(),
            new YouTubeAudioMixer(),
            NullLogger<YouTubeAndroidAutomation>.Instance,
            effectiveOptions);
    }

    /// <summary>A fixture recorded from a newer YouTube version than the default 21.37.42 set.</summary>
    private static UiHierarchy Fixture(string appVersion, string screen) =>
        FixtureLoader.LoadHierarchy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube", appVersion, screen, "hierarchy.xml"));

    private static DeviceVideoReference Video() => new("/sdcard/Movies/AtomikSocialFlow/asf-test-clip.mp4", "1000028976", "content://media/external/video/media/1000028976", 5250019);

    private static DeviceInfo Device() => new(Serial, "Pixel 8", "Google", "17", 37, DeviceState.Device, "1");

    [Fact]
    public async Task OpenAppAsync_AlreadyOnHome_SucceedsWithNoRecoveryBackPresses()
    {
        var adb = new FakeAdbClient { CurrentActivity = HomeActivity };
        adb.EnqueueHierarchy(Fixture("Home"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.DeviceSerial.ShouldBe(Serial);
        result.Value.Platform.ShouldBe(Platform.YouTube);
        adb.LaunchedIntents.ShouldHaveSingleItem();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_SomeOtherScreenShowing_RecoversWithASingleBackPress()
    {
        var adb = new FakeAdbClient { CurrentActivity = HomeActivity };

        // The initial 15 s wait for Home (polling every 500 ms) sees some other screen every time
        // (ShortsCamera never resolves "Create", so it never counts as Home); once it gives up,
        // OpenAppAsync presses Back once and the very next dump (queued last) shows Home.
        // 15 s / 500 ms poll interval = 30 rounds, plus the one final dump taken exactly at the
        // deadline before WaitForScreenAsync gives up = 31 dumps to exhaust.
        var shortsCamera = Fixture("ShortsCamera");
        for (var i = 0; i < 31; i++)
        {
            adb.EnqueueHierarchy(shortsCamera);
        }

        adb.EnqueueHierarchy(Fixture("Home"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
    }

    [Fact]
    public async Task OpenAppAsync_DiscardEditsSheetShowing_ByDefault_StopsWithDraftPromptGuidanceAndTouchesNothing()
    {
        // Hardware run 2026-09-22 (YouTube 21.37.47): an interrupted session left the Shorts creator open; the
        // recovery loop's Back press made YouTube show "Discard edits / Save as draft / Cancel", and Back on that
        // sheet only cancels it, so Home was never reached and every run failed at 'Unknown'. Deciding what to do
        // with somebody's edits is the user's call by default.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("21.37.47", "DiscardEditsPrompt"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        result.Error.Message.ShouldContain("Discard edits");
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_DiscardEditsSheetShowing_WithDiscardOption_TapsDiscardEditsAndReachesHome()
    {
        var adb = new FakeAdbClient { CurrentActivity = HomeActivity };
        adb.EnqueueActivity(CreationModesActivity); // the sheet is detected inside the creator activity...
        adb.EnqueueHierarchy(Fixture("21.37.47", "DiscardEditsPrompt")); // wait Home-or-sheet
        adb.EnqueueHierarchy(Fixture("21.37.47", "DiscardEditsPrompt")); // resolve "Discard edits" for the tap
        adb.EnqueueHierarchy(Fixture("Home")); // ...and YouTube lands on Home afterwards
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(1); // only "Discard edits"
        adb.PressedKeys.ShouldBeEmpty();

        // Hardware 2026-09-22 evening (YouTube 21.37.47): the sheet's resource ids are the opposite of what the
        // catalog first assumed (close_bottom_sheet_reshoot = "Discard edits", close_bottom_sheet_exit = "Save as
        // draft"), so the tap must be checked against the node that actually carries the "Discard edits" desc.
        var sheet = Fixture("21.37.47", "DiscardEditsPrompt");
        var discardNode = sheet.AllNodes().Single(n => n.ContentDescription == "Discard edits" && n.Clickable);
        var saveNode = sheet.AllNodes().Single(n => n.ContentDescription == "Save as draft" && n.Clickable);
        discardNode.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Discard edits' {discardNode.Bounds}");
        saveNode.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Save as draft'");
    }

    [Fact]
    public void SelectorCatalog_DiscardEditsSheet_DiscardAndSaveDraftResolveToDifferentNodesByDescription()
    {
        var catalog = YouTubeSelectorCatalogLoader.Load().Value;
        var sheet = Fixture("21.37.47", "DiscardEditsPrompt");

        var discard = SelectorResolver.Resolve(catalog.GetSelector(YouTubeSelectors.DiscardEditsDiscard), sheet);
        var saveDraft = SelectorResolver.Resolve(catalog.GetSelector(YouTubeSelectors.DiscardEditsSaveDraft), sheet);

        discard.ShouldNotBeNull();
        saveDraft.ShouldNotBeNull();
        discard.Node.ContentDescription.ShouldBe("Discard edits");
        saveDraft.Node.ContentDescription.ShouldBe("Save as draft");
        discard.Node.Bounds.ShouldNotBe(saveDraft.Node.Bounds);
    }

    [Fact]
    public async Task OpenAppAsync_CameraCloseSheetShowing_ByDefault_StopsWithGuidanceAndTouchesNothing()
    {
        // Hardware 2026-09-22 evening: after "Discard edits" YouTube returned to the camera with the clip still in
        // the project, and closing the camera asked "Delete / Save and exit / Cancel" — a second sheet the
        // recovery loop could not escape with Back.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("21.37.47", "CameraCloseSheet"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        result.Error.Message.ShouldContain("Delete");
        result.Error.Message.ShouldContain("Save and exit");
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_CameraCloseSheetShowing_WithDiscardOption_TapsDeleteThenBacksOutOfTheEmptyCamera()
    {
        var adb = new FakeAdbClient { CurrentActivity = HomeActivity };
        adb.EnqueueActivity(CreationModesActivity, CreationModesActivity); // the sheet, then the empty camera; Home afterwards
        adb.EnqueueHierarchy(Fixture("21.37.47", "CameraCloseSheet")); // wait Home-or-sheet
        adb.EnqueueHierarchy(Fixture("21.37.47", "CameraCloseSheet")); // resolve "Delete" for the tap
        adb.EnqueueHierarchy(Fixture("ShortsCamera")); // "Delete" leaves the empty camera...
        adb.EnqueueHierarchy(Fixture("Home")); // ...and one Back press reaches Home
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(1);
        var sheet = Fixture("21.37.47", "CameraCloseSheet");
        var deleteNode = sheet.AllNodes().Single(n => n.ContentDescription == "Delete" && n.Clickable);
        var saveNode = sheet.AllNodes().Single(n => n.ContentDescription == "Save and exit" && n.Clickable);
        deleteNode.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Delete' {deleteNode.Bounds}");
        saveNode.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Save and exit'");
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
        adb.CallLog.ShouldNotContain(c => c.Operation == "ExecuteShellAsync" && c.Detail.Contains("force-stop", StringComparison.Ordinal));
    }

    /// <summary>Dumps consumed while Home is never reached: the 15 s initial wait (31 polls) plus five
    /// 5 s waits after each Back press (11 polls each) — see OpenAppAsync_SomeOtherScreenShowing_RecoversWithASingleBackPress.</summary>
    private const int DumpsUntilBackRecoveryGivesUp = 31 + (5 * 11);

    [Fact]
    public async Task OpenAppAsync_PhoneLocked_StopsWithDeviceLockedBeforeTouchingAnything()
    {
        // UI run 2026-09-22: the phone dozed off between runs; every dump was System UI's lock screen.
        var adb = new FakeAdbClient
        {
            CurrentActivity = HomeActivity,
            ShellResponder = command => command.ToString().Contains("dumpsys window", StringComparison.Ordinal)
                ? new ShellResult(0, "  mDreamingLockscreen=true\n  KeyguardShowing=true\n", string.Empty, TimeSpan.Zero)
                : new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero),
        };
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DeviceLocked);
        result.Error.Message.ShouldContain("unlock");
        adb.LaunchedIntents.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_BackNeverReachesHome_WithDiscardOption_ForceStopsAndRelaunchesYouTube()
    {
        // Hardware run 2026-09-22: launched on the previous run's review screen, YouTube walked through
        // screens the catalog does not know and finally exited to the launcher, so Back could never win.
        var adb = new FakeAdbClient { CurrentActivity = HomeActivity };
        var unknown = Fixture("ShortsCamera");
        for (var i = 0; i < DumpsUntilBackRecoveryGivesUp; i++)
        {
            adb.EnqueueHierarchy(unknown);
        }

        adb.EnqueueHierarchy(Fixture("Home")); // first dump after the cold relaunch
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.PressedKeys.Count.ShouldBe(5);
        adb.CallLog.ShouldContain(c => c.Operation == "ExecuteShellAsync" && c.Detail.Contains("force-stop", StringComparison.Ordinal));
        adb.LaunchedIntents.Count.ShouldBe(2);
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_BackNeverReachesHome_ByDefault_StopsWithGuidanceInsteadOfKillingTheApp()
    {
        var adb = new FakeAdbClient { CurrentActivity = HomeActivity };
        var unknown = Fixture("ShortsCamera");
        for (var i = 0; i < DumpsUntilBackRecoveryGivesUp; i++)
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
    }

    [Fact]
    public async Task NavigateToReviewAsync_ReadyForReviewScreen_ReturnsReadyAndTapsNothing()
    {
        var adb = new FakeAdbClient
        {
            CurrentActivity = "com.google.android.youtube/com.google.android.apps.youtube.app.extensions.upload.UploadActivity",
        };
        adb.EnqueueHierarchy(Fixture("UploadDetailsReadyForReview"));
        adb.EnqueueHierarchy(Fixture("UploadDetailsReadyForReview"));
        var automation = BuildAutomation(adb);

        var result = await automation.NavigateToReviewAsync(new PlatformSession(Serial, Platform.YouTube), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var ready = result.Value.ShouldBeOfType<ReviewReadiness.Ready>();
        ready.ScreenName.ShouldBe(YouTubeSelectors.Screens.UploadDetailsReadyForReview);

        // The whole point of this step: it must never tap the upload or save-draft controls.
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task NavigateToReviewAsync_StillOnUploadDetailsExpanded_ReturnsNotReady()
    {
        var adb = new FakeAdbClient
        {
            CurrentActivity = "com.google.android.youtube/com.google.android.apps.youtube.app.extensions.upload.UploadActivity",
        };
        adb.EnqueueHierarchy(Fixture("UploadDetailsExpanded"));
        var automation = BuildAutomation(adb);

        var result = await automation.NavigateToReviewAsync(new PlatformSession(Serial, Platform.YouTube), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<ReviewReadiness.NotReady>();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenCreatorAsync_DraftPromptShown_ByDefault_FailsWithDraftPromptErrorAndTapsNothingElse()
    {
        // Hardware run 2026-09-22: an interrupted earlier session leaves a draft, and tapping Create shows
        // "Continue your draft video?" (Continue / Start over). Discarding somebody's draft is destructive,
        // so the default is to stop and tell the user.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // tap Create
        adb.EnqueueHierarchy(Fixture("DraftPrompt")); // wait camera-or-prompt
        var automation = BuildAutomation(adb);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        adb.Taps.Count.ShouldBe(1); // only the Create button
    }

    [Fact]
    public async Task OpenCreatorAsync_DraftPromptShown_WithDiscardOption_TapsStartOverAndContinuesToGallery()
    {
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // tap Create
        adb.EnqueueHierarchy(Fixture("DraftPrompt")); // wait camera-or-prompt
        adb.EnqueueHierarchy(Fixture("DraftPrompt")); // tap Start over
        adb.EnqueueHierarchy(Fixture("ShortsCamera")); // wait ShortsCamera
        adb.EnqueueHierarchy(Fixture("ShortsCamera")); // tap gallery button
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // wait GalleryPicker
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(3); // Create, Start over, gallery import
    }

    private const string Fixture2147 = "21.47.483";

    [Fact]
    public async Task OpenCreatorAsync_CreateOpensGalleryDirectly_2147_SucceedsWithoutTheCameraStep()
    {
        // Run 0b9c9f4e (2026-12-03, YouTube 21.47.483, docs/plan/12 S30): Create now opens the "Create from gallery"
        // sheet itself; the Shorts camera is skipped, and the run died waiting 15 s for [ShortsCamera, DraftPrompt].
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // tap Create
        adb.EnqueueHierarchy(Fixture(Fixture2147, "GalleryPicker")); // wait camera / gallery / draft prompt
        var automation = BuildAutomation(adb);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(1); // only Create: there is no gallery-import button to tap
    }

    [Fact]
    public async Task OpenCreatorAsync_CameraFirst_2137_StillTapsTheGalleryImportButton()
    {
        // AC-12.2: a phone still on the old camera-first flow keeps working.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // tap Create
        adb.EnqueueHierarchy(Fixture("ShortsCamera")); // wait camera / gallery / draft prompt
        adb.EnqueueHierarchy(Fixture("ShortsCamera")); // tap gallery import
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // wait GalleryPicker
        var automation = BuildAutomation(adb);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(2); // Create, gallery import
    }

    [Fact]
    public async Task OpenCreatorAsync_2147_ShortsCameraStillShownByCreate_TapsTheGalleryImportButton()
    {
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // tap Create
        adb.EnqueueHierarchy(Fixture(Fixture2147, "ShortsCamera")); // wait
        adb.EnqueueHierarchy(Fixture(Fixture2147, "ShortsCamera")); // tap gallery import
        adb.EnqueueHierarchy(Fixture(Fixture2147, "GalleryPicker")); // wait GalleryPicker
        var automation = BuildAutomation(adb);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(2);
    }

    [Fact]
    public async Task OpenCreatorAsync_DraftPromptThenStartOverLandsOnGalleryDirectly_DoesNotTapGalleryImport()
    {
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // tap Create
        adb.EnqueueHierarchy(Fixture("DraftPrompt")); // wait
        adb.EnqueueHierarchy(Fixture("DraftPrompt")); // tap Start over
        adb.EnqueueHierarchy(Fixture(Fixture2147, "GalleryPicker")); // wait camera / gallery
        var automation = BuildAutomation(adb, options: new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(2); // Create, Start over
    }

    [Fact]
    public async Task SelectVideoAsync_2147_GalleryNextGoesStraightToTheEditor_TapsThumbnailAndNextOnly()
    {
        // docs/plan/12 S31/S32: 21.47.483 skips the trim screen and shows an extra "Help me edit" button in the editor.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture(Fixture2147, "GalleryPicker")); // find thumbnail by file name
        adb.EnqueueHierarchy(Fixture(Fixture2147, "GalleryPickerSelected")); // wait GalleryPickerSelected
        adb.EnqueueHierarchy(Fixture(Fixture2147, "GalleryPickerSelected")); // tap Next
        adb.EnqueueHierarchy(Fixture(Fixture2147, "ShortsEditorNoTrim")); // pre-pause: no trim preview here, so no tap
        adb.EnqueueHierarchy(Fixture(Fixture2147, "ShortsEditorNoTrim")); // wait TrimScreen or ShortsEditor
        var automation = BuildAutomation(adb);
        var video = new DeviceVideoReference(
            "/sdcard/Movies/AtomikSocialFlow/sample-short-04_22d368b2.mp4", "1", "content://media/external/video/media/1", 1);

        var result = await automation.SelectVideoAsync(new PlatformSession(Serial, Platform.YouTube), video, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(2);
    }

    [Fact]
    public void Catalog_AppVersionRange_AcceptsYouTube2147AndTheOlderRecordedVersions()
    {
        var catalog = YouTubeSelectorCatalogLoader.Load().Value;

        AppVersionRange.IsSatisfiedBy(catalog.AppVersionRange, "21.47.483").ShouldBeTrue();
        AppVersionRange.IsSatisfiedBy(catalog.AppVersionRange, "21.37.47").ShouldBeTrue();
        AppVersionRange.IsSatisfiedBy(catalog.AppVersionRange, "21.37.42").ShouldBeTrue();
    }

    [Fact]
    public async Task SelectMusicAsync_ResultsPopulateAfterDelay_WaitsForRowsThenSelects()
    {
        // Hardware run 2026-09-22: the results screen is detected as soon as the (still empty) results list
        // exists, before YouTube has loaded any rows. The step must wait for rows instead of matching nothing.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("ShortsEditor")); // tap sound button
        adb.EnqueueHierarchy(Fixture("SoundPicker")); // wait SoundPicker
        adb.EnqueueHierarchy(Fixture("SoundPicker")); // tap search field
        adb.EnqueueHierarchy(Fixture("SoundSearch")); // wait SoundSearch
        adb.EnqueueHierarchy(Fixture("SoundSearch")); // tap search input (inside TypeIntoAsync)
        adb.EnqueueHierarchy(Fixture("SoundSearchTyped")); // read back typed text
        adb.EnqueueHierarchy(Fixture("SoundSearchResults")); // wait SoundSearchResults
        adb.EnqueueHierarchy(Fixture("SoundSearchTyped")); // rows not loaded yet (no results list at all)
        adb.EnqueueHierarchy(Fixture("SoundResultTapped")); // rows loaded (each row appears twice in the dump)
        adb.EnqueueHierarchy(Fixture("SoundResultTapped")); // re-locate the tapped row / "Add this music to your video"
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // wait ShortsEditorWithSound
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // read sound button title
        var automation = BuildAutomation(adb);

        // The SoundResultTapped fixture has the first row ("Atomik Circus (2004) Trailer" by Smeagol) expanded with
        // its "Add this music to your video" button, so that is the track matched here. The recorded
        // SoundSearchTyped fixture echoes "Atomik Circus", so that is the query typed.
        var track = new MusicTrack("t-trailer", artist: "Smeagol", title: "Atomik Circus (2004) Trailer");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "Atomik Circus");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.YouTube), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicSelectionOutcome.Selected>();
        // sound button, search field, search input, result row, "Add this music to your video"
        adb.Taps.Count.ShouldBe(5);
    }

    [Fact]
    public async Task SelectMusicAsync_NoConfidentMatch_LeavesPickerOpenAndTapsNoRowOrAddButton()
    {
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("ShortsEditor")); // tap sound button
        adb.EnqueueHierarchy(Fixture("SoundPicker")); // wait SoundPicker
        adb.EnqueueHierarchy(Fixture("SoundPicker")); // tap search field
        adb.EnqueueHierarchy(Fixture("SoundSearch")); // wait SoundSearch
        adb.EnqueueHierarchy(Fixture("SoundSearch")); // tap search input (inside TypeIntoAsync)
        adb.EnqueueHierarchy(Fixture("SoundSearchTyped")); // read back typed text ("Atomik Circus")
        adb.EnqueueHierarchy(Fixture("SoundSearchResults")); // wait SoundSearchResults
        adb.EnqueueHierarchy(Fixture("SoundSearchResults")); // resolve results list / read rows
        var automation = BuildAutomation(adb);

        // A track nothing in the recorded "Atomik Circus" results resembles.
        var track = new MusicTrack("t1", artist: "Totally Unrelated Artist", title: "Completely Different Song");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "Atomik Circus");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.YouTube), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var notFound = result.Value.ShouldBeOfType<MusicSelectionOutcome.NotFound>();
        notFound.Query.ShouldBe("Atomik Circus");
        notFound.Candidates.ShouldNotBeEmpty();

        // Sound button, search field, search input: exactly those 3 taps, nothing more (no row, no
        // "Add this music to your video").
        adb.Taps.Count.ShouldBe(3);
    }

    [Fact]
    public async Task SelectVideoAsync_HappyPath_TapsThumbnailNextAndDoneInOrder()
    {
        // The trim preview is already paused in both recorded TrimScreen fixtures (the "Play" overlay is
        // visible), so both PausePreviewAsync calls (survey S3) should be no-ops: only the thumbnail, Next
        // and Done controls get tapped.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // find thumbnail by file name
        adb.EnqueueHierarchy(Fixture("GalleryPickerSelected")); // wait GalleryPickerSelected
        adb.EnqueueHierarchy(Fixture("GalleryPickerSelected")); // tap Next
        adb.EnqueueHierarchy(Fixture("TrimScreen")); // pre-pause preview (blind, before the screen is detected)
        adb.EnqueueHierarchy(Fixture("TrimScreen")); // wait TrimScreen
        adb.EnqueueHierarchy(Fixture("TrimScreen")); // second pause (no-op: already paused)
        adb.EnqueueHierarchy(Fixture("TrimScreen")); // tap Done
        adb.EnqueueHierarchy(Fixture("ShortsEditor")); // wait ShortsEditor
        var automation = BuildAutomation(adb);

        var result = await automation.SelectVideoAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        // thumbnail, Next, Done — in that order; neither pre-pause call tapped the (already paused) preview.
        adb.Taps.Count.ShouldBe(3);
        adb.CallLog.Count(c => c.Operation == nameof(IAdbClient.SendTapAsync)).ShouldBe(3);
    }

    [Fact]
    public async Task SelectVideoAsync_EditorOpensWithoutTrimScreen_SucceedsAfterThumbnailAndNextOnly()
    {
        // Pixel 11 Pro, YouTube 21.37.42 (2026-09-23): after gallery Next the app went straight to the Shorts editor,
        // with no trim screen, and the run failed waiting 15 s for 'TrimScreen'. Either screen must be accepted.
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("GalleryPicker")); // find thumbnail by file name
        adb.EnqueueHierarchy(Fixture("GalleryPickerSelected")); // wait GalleryPickerSelected
        adb.EnqueueHierarchy(Fixture("GalleryPickerSelected")); // tap Next
        adb.EnqueueHierarchy(Fixture("ShortsEditorPixel11NoTrim")); // pre-pause: no trim preview here, so no tap
        adb.EnqueueHierarchy(Fixture("ShortsEditorPixel11NoTrim")); // wait TrimScreen or ShortsEditor
        var automation = BuildAutomation(adb);

        var result = await automation.SelectVideoAsync(new PlatformSession(Serial, Platform.YouTube), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.Count.ShouldBe(2); // thumbnail, Next; no Done because there is no trim screen
    }

    [Fact]
    public async Task SelectVideoAsync_VideoNotInGallery_FailsNamingTheVideoWithoutTapping()
    {
        // Pixel 11 run (2026-09-23): the pushed video sorted a week back in "Recents" and the only error the
        // user saw was "Node not found after 3 scroll attempts".
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        for (var dump = 0; dump < 4; dump++)
        {
            adb.EnqueueHierarchy(Fixture("GalleryPicker")); // initial look + 3 scrolls, none showing the video
        }

        var automation = BuildAutomation(adb);
        var missing = new DeviceVideoReference("/sdcard/Movies/AtomikSocialFlow/not-in-gallery.mp4", "7", "content://media/external/video/media/7", 1);

        var result = await automation.SelectVideoAsync(new PlatformSession(Serial, Platform.YouTube), missing, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.SelectorNotFound);
        result.Error.Message.ShouldContain("not-in-gallery.mp4");
        result.Error.Message.ShouldContain("gallery");
        adb.Taps.ShouldBeEmpty();
    }

    /// <summary>A screenshot where only the Private row's radio (survey S20: x=94, row centre y=904 —
    /// bounds [0,810][1080,999] from the recorded <c>VisibilityPicker</c> fixture) reads as filled.</summary>
    private static RawScreenshot PrivateSelectedScreenshot() => FakeAdbClient.RawScreenshotWithPixels(
        1080, 2400, new RgbPixel(15, 15, 15), (new UiPoint(VisibilityPixelReader.RadioCentreX, 904), new RgbPixel(241, 241, 241)));

    /// <summary>A screenshot where only the Public row's radio (y=520) reads as filled — the picker's
    /// default before the automation ever taps anything (survey S20).</summary>
    private static RawScreenshot PublicSelectedScreenshot() => FakeAdbClient.RawScreenshotWithPixels(
        1080, 2400, new RgbPixel(15, 15, 15), (new UiPoint(VisibilityPixelReader.RadioCentreX, 520), new RgbPixel(241, 241, 241)));

    [Fact]
    public async Task EnterMetadataAsync_HappyPath_EntersTitleDescriptionAndConfirmsPrivateVisibility()
    {
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity, RawScreenshot = PrivateSelectedScreenshot() };
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // wait UploadDetails
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // tap caption field
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap "Show more"
        adb.EnqueueHierarchy(Fixture("UploadDetailsExpanded")); // tap "Add description" row
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // wait DescriptionEditor
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // tap description field
        adb.EnqueueHierarchy(Fixture("DescriptionEditorTyped")); // read description back
        adb.EnqueueHierarchy(Fixture("DescriptionEditorTyped")); // tap Back
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back again to confirm the title survived
        // FR-14 (docs/plan/09 §5.3): visibility row -> picker -> Private -> confirm -> Back -> details.
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap the Visibility row (nafRowIndex 0)
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPicker")); // wait VisibilityPicker
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPicker")); // tap the Private row
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPickerPrivate")); // resolve row bounds for the pixel read-back
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPickerPrivate")); // tap Back
        adb.EnqueueHierarchy(Fixture("21.37.47", "UploadDetailsPrivate")); // wait for the details screen again
        var automation = BuildAutomation(adb);

        // These exact strings match what the recorded UploadDetailsCaptionTyped/DescriptionEditorTyped
        // fixtures read back, so the read-back verification succeeds without a real device.
        var metadata = PublishMetadata.Create(
            "ASF survey title %26 test",
            "Line one of the description.\nLine two #shorts",
            YouTubeCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.YouTube), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var entered = result.Value.ShouldBeOfType<MetadataOutcome.Entered>();
        entered.VerifiedTitle.ShouldBe(metadata.Title);
        entered.VerifiedDescription.ShouldBe(metadata.Description);
        entered.VerifiedVisibility.ShouldBe("Private");

        // Next, caption field, "Show more", "Add description" row, description field, Back (existing 6),
        // then the Visibility row, the Private row and Back on the picker (3 more) = 9 taps. In particular,
        // details.uploadButton (forbidden) is never resolved here, and UiDriver.TapAsync would have thrown
        // ForbiddenActionException before any ADB call if a page object had tried; the save-draft control is
        // only ever tapped by SaveDraftAsync (FR-13).
        adb.Taps.Count.ShouldBe(9);

        var catalog = YouTubeSelectorCatalogLoader.Load().Value;
        var picker = Fixture("21.37.47", "VisibilityPicker");
        var privateRow = SelectorResolver.Resolve(catalog.GetSelector(YouTubeSelectors.VisibilityPrivateRow), picker)!.Node;
        var scheduleRow = SelectorResolver.Resolve(catalog.GetSelector(YouTubeSelectors.VisibilityScheduleRow), picker)!.Node;
        var privateTap = adb.Taps[7]; // 0-based: Next, caption, Show more, description row, description field, Back, Visibility row, Private row, Back
        privateRow.Bounds.Contains(privateTap).ShouldBeTrue($"tapped {privateTap}, expected inside the Private row {privateRow.Bounds}");
        scheduleRow.Bounds.Contains(privateTap).ShouldBeFalse("the tap landed on the Schedule row");

        // details.uploadButton is forbidden (Selectors/youtube.selectors.json), so UiDriver.TapAsync would have
        // thrown ForbiddenActionException before any ADB call if any step above had ever resolved it for a tap;
        // the call above completing successfully is itself proof it never did.
    }

    [Fact]
    public async Task EnterMetadataAsync_VisibilityStillPublicAfterTappingPrivate_ReturnsNullVerifiedVisibilityAndTapsNothingElse()
    {
        // FR-14 safety net: if the pixel read-back after tapping Private does not confirm it, the run must
        // not proceed to Back/the review screen — MetadataEntryStep pauses for the user instead.
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity, RawScreenshot = PublicSelectedScreenshot() };
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // wait UploadDetails
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // tap caption field
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap "Show more"
        adb.EnqueueHierarchy(Fixture("UploadDetailsExpanded")); // tap "Add description" row
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // wait DescriptionEditor
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // tap description field
        adb.EnqueueHierarchy(Fixture("DescriptionEditorTyped")); // read description back
        adb.EnqueueHierarchy(Fixture("DescriptionEditorTyped")); // tap Back
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back again
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap the Visibility row
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPicker")); // wait VisibilityPicker
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPicker")); // tap the Private row
        adb.EnqueueHierarchy(Fixture("21.37.47", "VisibilityPickerPrivate")); // resolve row bounds; the screenshot still reads Public
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create(
            "ASF survey title %26 test", "Line one of the description.\nLine two #shorts", YouTubeCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.YouTube), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var entered = result.Value.ShouldBeOfType<MetadataOutcome.Entered>();
        entered.VerifiedTitle.ShouldBe(metadata.Title);
        entered.VerifiedDescription.ShouldBe(metadata.Description);
        entered.VerifiedVisibility.ShouldBeNull();

        // The existing 6 taps, plus the Visibility row and the Private row: exactly 8. No tap on "Back" (the
        // picker is left open) because the read-back never confirmed Private.
        adb.Taps.Count.ShouldBe(8);
    }

    [Fact]
    public async Task EnterMetadataAsync_VisibilityPickerNeverAppears_ReturnsNullVerifiedVisibilityWithoutFailingTitleOrDescription()
    {
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity };
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // wait UploadDetails
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // tap caption field
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap "Show more"
        adb.EnqueueHierarchy(Fixture("UploadDetailsExpanded")); // tap "Add description" row
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // wait DescriptionEditor
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // tap description field
        adb.EnqueueHierarchy(Fixture("DescriptionEditorTyped")); // read description back
        adb.EnqueueHierarchy(Fixture("DescriptionEditorTyped")); // tap Back
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back again
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap the Visibility row

        // The picker never shows up: every dump of the 15 s wait (500 ms poll interval = 30 rounds, plus the
        // final dump taken exactly at the deadline = 31) keeps showing the (still recognisable) details screen.
        var stillOnDetails = Fixture("UploadDetailsCaptionTyped");
        for (var i = 0; i < 31; i++)
        {
            adb.EnqueueHierarchy(stillOnDetails);
        }

        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create(
            "ASF survey title %26 test", "Line one of the description.\nLine two #shorts", YouTubeCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.YouTube), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var entered = result.Value.ShouldBeOfType<MetadataOutcome.Entered>();
        entered.VerifiedTitle.ShouldBe(metadata.Title);
        entered.VerifiedDescription.ShouldBe(metadata.Description);
        entered.VerifiedVisibility.ShouldBeNull();

        // The existing 6 taps, plus the Visibility row: exactly 7. The picker never appeared, so nothing
        // inside it (Private row, Back) was ever tapped.
        adb.Taps.Count.ShouldBe(7);
    }

    [Fact]
    public async Task SaveDraftAsync_OnReviewScreen_TapsSaveDraftNotUploadAndReportsSavedWhenHomeFollows()
    {
        // FR-13 (user decision 2026-09-22). "Save draft" sits left of "Upload Short" on the review screen.
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity };
        adb.EnqueueHierarchy(Fixture("UploadDetailsReadyForReview")); // detect the review screen
        adb.EnqueueHierarchy(Fixture("UploadDetailsReadyForReview")); // resolve "Save draft" for the tap
        adb.EnqueueActivity(UploadActivity, HomeActivity);
        adb.EnqueueHierarchy(Fixture("Home")); // YouTube leaves the upload flow
        var automation = BuildAutomation(adb);

        var result = await automation.SaveDraftAsync(new PlatformSession(Serial, Platform.YouTube), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var saved = result.Value.ShouldBeOfType<DraftOutcome.Saved>();
        saved.ScreenAfter.ShouldBe(YouTubeSelectors.Screens.Home);
        adb.Taps.Count.ShouldBe(1);
        var review = Fixture("UploadDetailsReadyForReview");
        var saveDraft = review.AllNodes().Single(n => n.ShortResourceId == "shorts_snapshot_bottom_button");
        var upload = review.AllNodes().Single(n => n.ShortResourceId == "upload_bottom_button");
        saveDraft.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Save draft' {saveDraft.Bounds}");
        upload.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Upload Short'");
    }

    [Fact]
    public async Task SaveDraftAsync_NotOnReviewScreen_ReturnsUnverifiedAndTapsNothing()
    {
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity };
        adb.EnqueueHierarchy(Fixture("UploadDetailsExpanded"));
        var automation = BuildAutomation(adb);

        var result = await automation.SaveDraftAsync(new PlatformSession(Serial, Platform.YouTube), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<DraftOutcome.Unverified>();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task EnterMetadataAsync_TitleTypingRejectedAsUnsupportedText_ReturnsPartiallyEnteredTitleWithoutFailing()
    {
        // The device rejects non-ASCII text (docs/plan/07-youtube-ui-survey.md open question #4); the
        // workflow must be able to ask the user to type the title manually rather than treat this as a
        // hard failure.
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity };
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // wait UploadDetails
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // tap caption field
        adb.FailNext(nameof(IAdbClient.SendTextAsync), new Error(AdbErrorCodes.UnsupportedText, "Device rejected non-ASCII text."));
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create("Accents: éàç", "A description.", YouTubeCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.YouTube), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var partial = result.Value.ShouldBeOfType<MetadataOutcome.PartiallyEntered>();
        partial.Missing.ShouldBe(["title"]);
    }

    [Fact]
    public async Task EnterMetadataAsync_DescriptionTypingRejectedAsUnsupportedText_ReturnsPartiallyEnteredDescriptionAfterTitleSucceeds()
    {
        var adb = new FakeAdbClient { CurrentActivity = UploadActivity };
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // wait UploadDetails
        adb.EnqueueHierarchy(Fixture("UploadDetails")); // tap caption field
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // read caption back (title succeeds)
        adb.EnqueueHierarchy(Fixture("UploadDetailsCaptionTyped")); // tap "Show more"
        adb.EnqueueHierarchy(Fixture("UploadDetailsExpanded")); // tap "Add description" row
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // wait DescriptionEditor
        adb.EnqueueHierarchy(Fixture("DescriptionEditor")); // tap description field
        // The 1st SendTextAsync call types the title (must succeed); the 2nd types the description (fails).
        adb.FailAtOccurrence(nameof(IAdbClient.SendTextAsync), 2, new Error(AdbErrorCodes.UnsupportedText, "Device rejected non-ASCII text."));
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create("ASF survey title %26 test", "Accents: éàç", YouTubeCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.YouTube), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var partial = result.Value.ShouldBeOfType<MetadataOutcome.PartiallyEntered>();
        partial.Missing.ShouldBe(["description"]);
        adb.TypedText.ShouldBe([metadata.Title, metadata.Description]);
    }

    [Fact]
    public async Task ConfigureAudioMixAsync_HappyPath_AppliesAndVerifiesThenReturnsToEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = CreationModesActivity };
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // tap volume button
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // wait VolumeSheet
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // read original gain (100%, already matches target)
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // read music gain (100%, mismatches the 30% target)
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // resolve the music slider's bounds
        adb.EnqueueHierarchy(Fixture("VolumeSheetAdjusted")); // re-read the music gain after tapping the slider (30%)
        adb.EnqueueHierarchy(Fixture("VolumeSheetAdjusted")); // tap Done
        adb.EnqueueHierarchy(Fixture("ShortsEditorWithSound")); // wait ShortsEditorWithSound
        var automation = BuildAutomation(adb);

        var mix = new AudioMix(new Percentage(100), new Percentage(30));

        var result = await automation.ConfigureAudioMixAsync(new PlatformSession(Serial, Platform.YouTube), mix, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var applied = result.Value.ShouldBeOfType<AudioMixOutcome.Applied>();
        applied.VerifiedMix.OriginalVolume.Value.ShouldBe(100);
        applied.VerifiedMix.AddedMusicVolume.Value.ShouldBe(30);

        // Volume button, the music slider (the original track already matched 100% so no tap was needed
        // for it), Done: exactly those 3 taps.
        adb.Taps.Count.ShouldBe(3);
    }
}
