using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

public sealed class TikTokAndroidAutomationTests
{
    private const string Serial = "ABCDEF01234567";
    private const string SplashActivity = "com.zhiliaoapp.musically/com.ss.android.ugc.aweme.splash.SplashActivity";
    private const string EditorActivity = "com.zhiliaoapp.musically/com.ss.android.ugc.aweme.adaptation.saa.SAASceneWrapperActivity";
    private const string ChooseMusicActivity = "com.zhiliaoapp.musically/com.ss.android.ugc.aweme.choosemusic.activity.ChooseMusicActivity";

    /// <summary>Dumps consumed by a 15 s <c>WaitForScreenAsync</c> that never matches: 30 polls
    /// (every 500 ms) plus the one final dump taken exactly at the deadline (mirrors YouTube's own
    /// tests' documented count for the same shared <see cref="UiDriver" /> constants).</summary>
    private const int DumpsUntilFifteenSecondWaitGivesUp = 31;

    private static string FixturePath(string version, string screen) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiktok", version, screen, "hierarchy.xml");

    private static string FixturePath(string screen) => FixturePath("46.9.3", screen);

    private static UiHierarchy Fixture(string version, string screen) => FixtureLoader.LoadHierarchy(FixturePath(version, screen));

    private static UiHierarchy Fixture(string screen) => Fixture("46.9.3", screen);

    /// <summary>A real TikTok 47.1.3 fixture (docs/plan/11-music-failure-continues.md): the sound
    /// sheet's Search icon lost its content description (M1), the sound-search EditText's resource id
    /// changed <c>ht8</c> -&gt; <c>hvc</c> (M2), and rows/screens otherwise still detect and parse the
    /// same way as 46.9.3 (M4).</summary>
    private static UiHierarchy Fixture47(string screen) => Fixture("47.1.3", screen);

    /// <summary>Rebuilds <paramref name="hierarchy" /> with every sound-sheet row's "selected" action
    /// icons (M3/T6: 46.9.3's content-desc "Cut"/"Add to Favorites", or 47.1.3's description-free
    /// clickable pair, per <c>TikTokSoundSheetRow</c>'s own detection) neutralised, standing in for the
    /// "already deselected" state no fixture recorded a moment of (every real capture shows a row
    /// pre-selected) — the same idiom as <see cref="WithEditTextValue" />.</summary>
    private static UiHierarchy WithoutSelectedSoundRow(UiHierarchy hierarchy)
    {
        UiNode Rewrite(UiNode node, bool insideRow)
        {
            var nowInsideRow = insideRow || node.ShortResourceId == "vertical_item_music_new_rl";
            var children = node.Children.Select(child => Rewrite(child, nowInsideRow)).ToList();
            var neutralised = nowInsideRow && node.ClassName == "android.widget.ImageView" && node.Clickable
                ? node with { Clickable = false, ContentDescription = string.Empty }
                : node;
            return neutralised with { Children = children };
        }

        return new UiHierarchy(Rewrite(hierarchy.Root, insideRow: false), hierarchy.Rotation, hierarchy.RawXml);
    }

    /// <summary>Rebuilds <paramref name="hierarchy" /> with every <c>EditText</c> node's <c>Text</c>
    /// replaced by <paramref name="newText" />. Stands in for a state no fixture recorded (T9/T12: no
    /// capture shows the caption typed *and* the visibility already changed at once, or the caption
    /// typed on the exact confirmed-review layout) without inventing hand-written XML from scratch.</summary>
    private static UiHierarchy WithEditTextValue(UiHierarchy hierarchy, string newText)
    {
        UiNode Rewrite(UiNode node)
        {
            var children = node.Children.Select(Rewrite).ToList();
            var renamed = string.Equals(node.ClassName, "android.widget.EditText", StringComparison.Ordinal) ? node with { Text = newText } : node;
            return renamed with { Children = children };
        }

        return new UiHierarchy(Rewrite(hierarchy.Root), hierarchy.Rotation, hierarchy.RawXml);
    }

    /// <summary>Rebuilds <paramref name="hierarchy" /> with the visibility row's content description
    /// cleared, so <c>post.visibilityRow</c> (contentDescRegex <c>"^.* can view this post$"</c>) no
    /// longer resolves — standing in for a layout where the row cannot be found, without inventing
    /// hand-written XML from scratch (the same idiom as <see cref="WithEditTextValue" />).</summary>
    private static UiHierarchy WithoutVisibilityRow(UiHierarchy hierarchy)
    {
        UiNode Rewrite(UiNode node)
        {
            var children = node.Children.Select(Rewrite).ToList();
            var stripped = node.ContentDescription.EndsWith(" can view this post", StringComparison.Ordinal)
                ? node with { ContentDescription = string.Empty }
                : node;
            return stripped with { Children = children };
        }

        return new UiHierarchy(Rewrite(hierarchy.Root), hierarchy.Rotation, hierarchy.RawXml);
    }

    private static TikTokAndroidAutomation BuildAutomation(
        FakeAdbClient adb, FakeClock? clock = null, TikTokAutomationOptions? options = null, IScreenTextRecognizer? screenTextRecognizer = null)
    {
        var catalog = new TikTokSelectorCatalog(TikTokSelectorCatalogLoader.Load().Value);
        var uiDriverFactory = new UiDriverFactory(adb, clock ?? new FakeClock(), NullLoggerFactory.Instance);
        return new TikTokAndroidAutomation(
            uiDriverFactory,
            catalog,
            new TikTokMusicMatcher(),
            new TikTokAudioMixer(),
            NullLogger<TikTokAndroidAutomation>.Instance,
            options ?? new TikTokAutomationOptions(),
            screenTextRecognizer);
    }

    private static DeviceVideoReference Video() =>
        new("/sdcard/Movies/AtomikSocialFlow/asf-test-clip.mp4", "1000028976", "content://media/external/video/media/1000028976", 5250019);

    private static DeviceInfo Device() => new(Serial, "Pixel 8", "Google", "17", 37, DeviceState.Device, "1");

    [Fact]
    public async Task OpenAppAsync_AlreadyOnHome_SucceedsWithNoTapsOrBackPresses()
    {
        var adb = new FakeAdbClient { CurrentActivity = SplashActivity };
        adb.EnqueueHierarchy(Fixture("Home")); // pause-feed check: dump succeeds, "Create" resolves -> no tap
        adb.EnqueueHierarchy(Fixture("Home")); // WaitForScreenAsync's detect
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.DeviceSerial.ShouldBe(Serial);
        result.Value.Platform.ShouldBe(Platform.TikTok);
        adb.LaunchedIntents.ShouldHaveSingleItem();
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_FeedBlocksFirstDump_TapsFallbackPointOnceThenReachesHome()
    {
        // T1/T11: the feed autoplays and blocks uiautomator dump until it is tapped once.
        var adb = new FakeAdbClient { CurrentActivity = SplashActivity };
        adb.EnqueueUiNotIdle(1); // pause-feed check: the first raw dump fails "could not get idle state"
        adb.EnqueueHierarchy(Fixture("Home")); // WaitForScreenAsync's detect, idle after the blind tap
        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.ShouldHaveSingleItem(); // the blind pause tap; nothing else
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task OpenAppAsync_PhoneLocked_StopsWithDeviceLockedBeforeTouchingAnything()
    {
        var adb = new FakeAdbClient
        {
            CurrentActivity = SplashActivity,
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
    public async Task OpenAppAsync_NeverReachesHome_ByDefault_StopsWithGuidanceAfterTwoBackPresses()
    {
        // T10: "Back from the post page, Back from the editor (twice at most)". The camera fixture
        // never resolves Home, so every dump keeps missing until the 15 s wait, then two 5 s waits,
        // all give up.
        var adb = new FakeAdbClient { CurrentActivity = SplashActivity };
        var camera = Fixture("Camera");
        for (var i = 0; i < 1 + DumpsUntilFifteenSecondWaitGivesUp + (2 * 11); i++)
        {
            adb.EnqueueHierarchy(camera);
        }

        var automation = BuildAutomation(adb);

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.DraftPromptShown);
        adb.PressedKeys.ShouldBe([AndroidKey.Back, AndroidKey.Back]);
        adb.CallLog.ShouldNotContain(c => c.Operation == "ExecuteShellAsync" && c.Detail.Contains("force-stop", StringComparison.Ordinal));
    }

    [Fact]
    public async Task OpenAppAsync_NeverReachesHome_WithDiscardOption_ForceStopsAndRelaunches()
    {
        var adb = new FakeAdbClient { CurrentActivity = SplashActivity };
        var camera = Fixture("Camera");
        for (var i = 0; i < 1 + DumpsUntilFifteenSecondWaitGivesUp + (2 * 11); i++)
        {
            adb.EnqueueHierarchy(camera);
        }

        adb.EnqueueHierarchy(Fixture("Home")); // pause-feed check after relaunch
        adb.EnqueueHierarchy(Fixture("Home")); // WaitForScreenAsync's detect after relaunch
        var automation = BuildAutomation(adb, options: new TikTokAutomationOptions { DiscardExistingDraftOnEntry = true });

        var result = await automation.OpenAppAsync(Device(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.CallLog.ShouldContain(c => c.Operation == "ExecuteShellAsync" && c.Detail.Contains("force-stop", StringComparison.Ordinal));
        adb.LaunchedIntents.Count.ShouldBe(2);
    }

    [Fact]
    public async Task OpenCreatorAsync_ShareIntent_LandsInEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.TikTok), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.LaunchedIntents.ShouldHaveSingleItem();
        var intent = adb.LaunchedIntents[0];
        intent.Component.ShouldBe("com.zhiliaoapp.musically/com.ss.android.ugc.aweme.share.SystemShareActivity");
        intent.Action.ShouldBe("android.intent.action.SEND");
        intent.MimeType.ShouldBe("video/mp4");
        intent.GrantReadUriPermission.ShouldBeTrue();
        intent.UriExtras.ShouldNotBeNull();
        intent.UriExtras!["android.intent.extra.STREAM"].ShouldBe(Video().ContentUri);
    }

    [Fact]
    public async Task OpenCreatorAsync_NoContentUri_FailsWithoutLaunchingAnyIntent()
    {
        var adb = new FakeAdbClient();
        var automation = BuildAutomation(adb);
        var videoWithoutUri = new DeviceVideoReference("/sdcard/Movies/AtomikSocialFlow/asf-test-clip.mp4", "1000028976", null, 5250019);

        var result = await automation.OpenCreatorAsync(new PlatformSession(Serial, Platform.TikTok), videoWithoutUri, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        adb.LaunchedIntents.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectVideoAsync_EditorAlreadyShowing_SucceedsWithoutTapping()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.SelectVideoAsync(new PlatformSession(Serial, Platform.TikTok), Video(), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task SelectMusicAsync_TargetAlreadySelectedInFirstTabChecked_SkipsReselectTapAndClosesSheet()
    {
        // The recorded SoundSheet fixture already shows "Drive" selected (Cut/Add to Favorites icons,
        // T6); this simulates it being the first tab checked (Favorites) that happens to show it.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("Editor")); // tap sound button
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // wait SoundSheet
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // tap Favorites tab
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // ReadRowsAsync
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // wait EditorWithSound (after Back)
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // read sound button title
        var automation = BuildAutomation(adb);
        var track = new MusicTrack("t-drive", artist: "Atomik Circus", title: "Drive");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "Atomik Circus Drive");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var selected = result.Value.ShouldBeOfType<MusicSelectionOutcome.Selected>();
        selected.MatchedLabel.ShouldBe("Drive");

        // Sound button, Favorites tab: exactly those 2 taps. The row itself is never tapped (T6: it
        // was already selected, and tapping toggles), and Back (a key, not a tap) closes the sheet.
        adb.Taps.Count.ShouldBe(2);
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
    }

    [Fact]
    public async Task SelectMusicAsync_DifferentSoundAlreadySelected_DeselectsWrongRowThenSelectsTarget()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var soundSheet = Fixture("SoundSheet");
        adb.EnqueueHierarchy(Fixture("Editor")); // tap sound button
        adb.EnqueueHierarchy(soundSheet); // wait SoundSheet
        adb.EnqueueHierarchy(soundSheet); // tap Favorites tab
        adb.EnqueueHierarchy(soundSheet); // ReadRowsAsync
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // wait EditorWithSound
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // read sound button title
        var automation = BuildAutomation(adb);

        // "Drive"/Atomik Circus is the one shown selected in the fixture; the target here is "Lazy".
        var track = new MusicTrack("t-lazy", artist: "dotori sounds", title: "Lazy");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "dotori sounds Lazy");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicSelectionOutcome.Selected>();

        // Sound button, Favorites tab, the wrongly-selected "Drive" row (deselect), the target "Lazy"
        // row (select): exactly those 4 taps, in that order.
        adb.Taps.Count.ShouldBe(4);
        var driveRow = soundSheet.AllNodes()
            .First(n => n.ShortResourceId == "vertical_item_music_new_rl" && n.DescendantsAndSelf().Any(c => c.Text == "Drive"));
        var lazyRow = soundSheet.AllNodes()
            .First(n => n.ShortResourceId == "vertical_item_music_new_rl" && n.DescendantsAndSelf().Any(c => c.Text == "Lazy"));
        driveRow.Bounds.Contains(adb.Taps[2]).ShouldBeTrue("expected the 3rd tap to deselect 'Drive'");
        lazyRow.Bounds.Contains(adb.Taps[3]).ShouldBeTrue("expected the 4th tap to select 'Lazy'");
    }

    [Fact]
    public async Task SelectMusicAsync_NoConfidentMatchInAnyTab_ReturnsNotFoundAndNeverOpensSearch()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var soundSheet = Fixture("SoundSheet");
        adb.EnqueueHierarchy(Fixture("Editor")); // tap sound button
        adb.EnqueueHierarchy(soundSheet); // wait SoundSheet
        adb.EnqueueHierarchy(soundSheet); // tap Favorites
        adb.EnqueueHierarchy(soundSheet); // read rows (Favorites, simulated by the same fixture)
        adb.EnqueueHierarchy(soundSheet); // tap Recent
        adb.EnqueueHierarchy(soundSheet); // read rows (Recent, simulated)
        adb.EnqueueHierarchy(soundSheet); // tap For You
        adb.EnqueueHierarchy(soundSheet); // read rows (For You, simulated)
        var automation = BuildAutomation(adb);
        var track = new MusicTrack("t-unrelated", artist: "Totally Unrelated Artist", title: "Completely Different Song");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: "Totally Unrelated Artist Completely Different Song");

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var notFound = result.Value.ShouldBeOfType<MusicSelectionOutcome.NotFound>();
        notFound.Query.ShouldBe(selection.Query);
        notFound.Candidates.ShouldNotBeEmpty();

        // Sound button + 3 tab taps: exactly those 4 taps. No row is ever tapped (nothing matched), the
        // sheet is left open for a manual action (T-Q1), and TikTok's own search (T5) is never touched.
        adb.Taps.Count.ShouldBe(4);
        adb.PressedKeys.ShouldBeEmpty();
        adb.LaunchedIntents.ShouldBeEmpty();
    }

    /// <summary>Enqueues the dumps common to every OCR-search-fallback test up through "results are
    /// showing": tap sound button, wait SoundSheet, the three tabs (none matching), tap Search, wait
    /// SoundSearch, type the query, wait SoundSearchResults.</summary>
    private static void EnqueueUpToSearchResults(FakeAdbClient adb, string query)
    {
        // Search and its results live in a different activity (ChooseMusicActivity, T5); both screens'
        // detection requires it (activityRegex). EnqueueActivity answers screen detections in call
        // order regardless of which dump they pair with, so this covers all three detections up to and
        // including "wait SoundSearchResults" (SoundSheet, SoundSearch, SoundSearchResults) explicitly;
        // every later detection (back on the sheet, then the editor) falls back to CurrentActivity
        // (EditorActivity) once this queue is exhausted, matching the real app leaving
        // ChooseMusicActivity again once a row's checkmark returns to the sheet.
        adb.EnqueueActivity(EditorActivity, ChooseMusicActivity, ChooseMusicActivity);

        adb.EnqueueHierarchy(Fixture("Editor")); // tap sound button
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // wait SoundSheet
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // tap Favorites
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // read rows (Favorites)
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // tap Recent
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // read rows (Recent)
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // tap For You
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // read rows (For You) — none of the 3 tabs match
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // tap the sheet's own Search icon
        adb.EnqueueHierarchy(Fixture("SoundSearch")); // wait SoundSearch
        adb.EnqueueHierarchy(Fixture("SoundSearch")); // tap the query field
        adb.EnqueueHierarchy(WithEditTextValue(Fixture("SoundSearch"), query)); // read the typed query back
        adb.EnqueueHierarchy(Fixture("SoundSearchResultsRows")); // wait SoundSearchResults
    }

    /// <summary>A track nothing in the recorded <c>SoundSheet</c> fixture (Drive/Lazy/...) matches, so
    /// every OCR-fallback test reliably reaches the search step.</summary>
    private static MusicTrack GodzillaTrack() => new("t-godzilla", artist: "Atomik Circus", title: "Godzilla");

    // The five rows' real OCR text recorded from a live device screenshot (docs/tiktok-automation.md's
    // OCR search fallback) — row order matches the fixture's top-to-bottom document order.
    private static void EnqueueRealRowOcrResults(FakeScreenTextRecognizer recognizer)
    {
        recognizer.Enqueue("Godzilla", "Atomik Circus", "01:00 • 1 post");
        recognizer.Enqueue("Godzilla Appears", "[Terror Of M...", "Akira Ifukube", "00:34 • 2.8K posts");
        recognizer.Enqueue("Godzilla Title", "[Godzilla]", "Akira Ifukube", "00:42 • 2.6K posts");
        recognizer.Enqueue("Godzilla!", "Alexandre Desplat", "01:00 • 2.1K posts");
        recognizer.Enqueue("Come with Me (From Godzilla)", "Hollywood Session Singers", "01:00 • 2.1K posts");
    }

    [Fact]
    public async Task SelectMusicAsync_NoRecognizerConfigured_NeverOpensSearchOrCapturesAScreenshot()
    {
        // The default constructor argument (no IScreenTextRecognizer) must behave exactly as before
        // this feature existed: no Search tap, no screenshot capture, NotFound after the three tabs.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var soundSheet = Fixture("SoundSheet");
        adb.EnqueueHierarchy(Fixture("Editor"));
        adb.EnqueueHierarchy(soundSheet);
        adb.EnqueueHierarchy(soundSheet);
        adb.EnqueueHierarchy(soundSheet);
        adb.EnqueueHierarchy(soundSheet);
        adb.EnqueueHierarchy(soundSheet);
        adb.EnqueueHierarchy(soundSheet);
        adb.EnqueueHierarchy(soundSheet);
        var automation = BuildAutomation(adb); // screenTextRecognizer: null

        var selection = MusicSelection.Create(GodzillaTrack(), MusicSelectionMode.Automatic, query: "Atomik Circus Godzilla");
        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<MusicSelectionOutcome.NotFound>();
        adb.Taps.Count.ShouldBe(4); // sound button + 3 tabs, exactly as before OCR existed
        adb.CallLog.ShouldNotContain(c => c.Operation == nameof(IAdbClient.CaptureRawScreenshotAsync));
    }

    [Fact]
    public async Task SelectMusicAsync_OcrFindsMatchInSearchResults_TapsTheCheckmarkAndSelects()
    {
        const string query = "Atomik Circus Godzilla";
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        EnqueueUpToSearchResults(adb, query);
        adb.EnqueueHierarchy(Fixture("SoundSearchResultsRows")); // DumpAsync inside the OCR page loop
        adb.RawScreenshot = FakeAdbClient.SolidRawScreenshot(1080, 2410, new RgbPixel(255, 255, 255));
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // wait SoundSheet after tapping the checkmark
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // wait EditorWithSound (after Back)
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // read sound button title

        var recognizer = new FakeScreenTextRecognizer();
        EnqueueRealRowOcrResults(recognizer);
        var automation = BuildAutomation(adb, screenTextRecognizer: recognizer);
        var selection = MusicSelection.Create(GodzillaTrack(), MusicSelectionMode.Automatic, query: query);

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicSelectionOutcome.Selected>();

        // Search icon, the query field (TypeIntoAsync taps it to focus it), checkmark: three extra
        // taps on top of sound button + 3 tabs.
        adb.Taps.Count.ShouldBe(7);
        adb.TypedText.ShouldContain(query);
        adb.PressedKeys.ShouldContain(AndroidKey.Enter);

        // Row 0's real recorded geometry: cover right edge 205, checkmark left edge 881, an 8 px pad on
        // each side, and the note-glyph icon at [236,1135]-[278,1177] masked out (docs/tiktok-automation.md).
        recognizer.Calls.Count.ShouldBe(5);
        recognizer.Calls[0].Region.ShouldBe(new UiBounds(213, 1101, 873, 1316));
        recognizer.Calls[0].MaskRegions.ShouldContain(new UiBounds(236, 1135, 278, 1177));

        // The checkmark's own bounds for row 0 (T5: it is clickable="false" at every level, tapped by
        // raw coordinate) — the tap must land inside it.
        var checkBounds = new UiBounds(881, 1167, 1038, 1251);
        adb.Taps.ShouldContain(t => checkBounds.Contains(t));
    }

    [Fact]
    public async Task SelectMusicAsync_OcrFindsAmbiguousMatches_ReturnsAmbiguousWithoutTappingAnyCheckmark()
    {
        const string query = "Akira Ifukube Terror";
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var track = new MusicTrack("t-terror", artist: "Akira Ifukube", title: "Terror");
        EnqueueUpToSearchResults(adb, query);
        adb.EnqueueHierarchy(Fixture("SoundSearchResultsRows")); // DumpAsync inside the OCR page loop
        adb.RawScreenshot = FakeAdbClient.SolidRawScreenshot(1080, 2410, new RgbPixel(255, 255, 255));

        var recognizer = new FakeScreenTextRecognizer();
        recognizer.Enqueue("Terror", "Akira Ifukube", "00:30 • 1 post");
        recognizer.Enqueue("Terror (Alt Mix)", "Akira Ifukube", "00:30 • 1 post");
        recognizer.Enqueue("Godzilla Title", "[Godzilla]", "Akira Ifukube", "00:42 • 2.6K posts");
        recognizer.Enqueue("Godzilla!", "Alexandre Desplat", "01:00 • 2.1K posts");
        recognizer.Enqueue("Come with Me (From Godzilla)", "Hollywood Session Singers", "01:00 • 2.1K posts");
        var automation = BuildAutomation(adb, screenTextRecognizer: recognizer);
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: query);

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var ambiguous = result.Value.ShouldBeOfType<MusicSelectionOutcome.Ambiguous>();
        ambiguous.Candidates.Count.ShouldBe(2);
        adb.Taps.Count.ShouldBe(6); // sound button + 3 tabs + the search icon + the query field; no checkmark tap
    }

    [Fact]
    public async Task SelectMusicAsync_OcrFindsNoMatchOnAnyPage_SwipesBetweenPagesThenReturnsNotFound()
    {
        const string query = "Someone Else Entirely Unrelated Song";
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var track = new MusicTrack("t-unrelated", artist: "Someone Else Entirely", title: "Unrelated Song");
        EnqueueUpToSearchResults(adb, query);
        for (var page = 0; page < 3; page++)
        {
            adb.EnqueueHierarchy(Fixture("SoundSearchResultsRows")); // DumpAsync inside the OCR page loop
        }

        adb.RawScreenshot = FakeAdbClient.SolidRawScreenshot(1080, 2410, new RgbPixel(255, 255, 255));

        var recognizer = new FakeScreenTextRecognizer();
        for (var page = 0; page < 3; page++)
        {
            EnqueueRealRowOcrResults(recognizer); // none of the real rows match "Someone Else Entirely"
        }

        var automation = BuildAutomation(adb, screenTextRecognizer: recognizer);
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: query);

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var notFound = result.Value.ShouldBeOfType<MusicSelectionOutcome.NotFound>();
        notFound.Query.ShouldBe(query);
        notFound.Candidates.ShouldNotBeEmpty();

        recognizer.Calls.Count.ShouldBe(15); // 3 pages * 5 rows
        adb.Swipes.Count.ShouldBe(2); // between pages 1->2 and 2->3; never after the last page
        adb.Taps.Count.ShouldBe(6); // sound button + 3 tabs + the search icon + the query field; no checkmark ever matched
    }

    [Fact]
    public async Task VerifyMusicSelectedAsync_TitleMatches_ReturnsVerified()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithSound"));
        var automation = BuildAutomation(adb);
        var track = new MusicTrack("t1", artist: "Somebody", title: "Drive");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic);

        var result = await automation.VerifyMusicSelectedAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<MusicVerification.Verified>();
    }

    [Fact]
    public async Task VerifyMusicSelectedAsync_NoSoundAdded_ReturnsMismatch()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);
        var track = new MusicTrack("t1", artist: "Somebody", title: "Drive");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic);

        var result = await automation.VerifyMusicSelectedAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<MusicVerification.Mismatch>();
    }

    [Fact]
    public async Task ConfigureAudioMixAsync_HappyPath_ReopensSoundSheetThenVolumeSheetAndReturnsToEditor()
    {
        // No screenshot is configured, so the mixer reports Unverified (T7/T-Q2) — this test is about
        // proving the navigation/tap sequence, which TikTokSliderPixelScannerTests/TikTokAudioMixerTests
        // already cover numerically.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // tap sound button (reopen sheet)
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // wait SoundSheet
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // tap Volume
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // wait VolumeSheet
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // mixer: resolve original slider (for tap)
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // mixer: resolve original slider (read-back)
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // mixer: resolve music slider (for tap)
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // mixer: resolve music slider (read-back)
        adb.EnqueueHierarchy(Fixture("VolumeSheet")); // tap Done
        adb.EnqueueHierarchy(Fixture("SoundSheet")); // wait SoundSheet (after Done)
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // wait EditorWithSound (after Back)
        var automation = BuildAutomation(adb);
        var mix = new AudioMix(new Percentage(100), new Percentage(30));

        var result = await automation.ConfigureAudioMixAsync(new PlatformSession(Serial, Platform.TikTok), mix, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>();

        // Sound button, Volume, original slider, music slider, Done: exactly those 5 taps.
        adb.Taps.Count.ShouldBe(5);
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
    }

    [Fact]
    public async Task EnterMetadataAsync_HappyPath_TypesCaptionAndNeverOpensWhoCanViewSheet()
    {
        // 2026-09-28 user decision: skip "Who can view this post" for TikTok (reversing FR-14 for this
        // platform only) — the post stays at whatever TikTok already defaults to ("Everyone" on the
        // recorded fixtures), read back once, read-only, for logging only.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        const string caption = "ASF survey - do not post #test";
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("PostPage")); // wait PostPage
        adb.EnqueueHierarchy(Fixture("PostPage")); // tap caption field
        adb.EnqueueHierarchy(Fixture("PostPageTyped")); // read caption back after typing (real recording)
        adb.EnqueueHierarchy(Fixture("PostPageTyped")); // read-only visibility-row resolve (never tapped)
        adb.EnqueueHierarchy(WithEditTextValue(Fixture("PostPageTyped"), caption)); // final caption read-back
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create(caption, string.Empty, TikTokCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.TikTok), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var entered = result.Value.ShouldBeOfType<MetadataOutcome.Entered>();
        entered.VerifiedTitle.ShouldBe(caption);
        entered.VerifiedDescription.ShouldBe(string.Empty);
        entered.VerifiedVisibility.ShouldBe("Everyone"); // read back for logging only; never set.

        // Tap Next, tap the caption field: exactly those 2 taps. The visibility row is resolved
        // read-only (ResolveAsync, no tap) and "Who can view this post" is never opened at all — the
        // dump queue above has no fixtures for that sheet, so the run would have failed if the code
        // still tried to reach it.
        adb.Taps.Count.ShouldBe(2);
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task EnterMetadataAsync_CaptionEndsWithHashtag_StillTypesASpaceToCloseTagSuggestions()
    {
        // Pixel 11 Pro (2026-09-23, T14): a caption ending in "#TextToSpeech" left TikTok's hashtag
        // suggestion list open over the whole post page. The fix (a trailing space) still runs
        // unconditionally right after typing, even though nothing is tapped afterwards any more (the
        // visibility sheet this originally protected a tap into is no longer opened at all).
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        const string caption = "ASF survey - do not post #test";
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("PostPage")); // wait PostPage
        adb.EnqueueHierarchy(Fixture("PostPage")); // tap caption field
        adb.EnqueueHierarchy(Fixture("PostPageTyped")); // read caption back after typing (real recording)
        adb.EnqueueHierarchy(Fixture("PostPageTyped")); // read-only visibility-row resolve
        adb.EnqueueHierarchy(WithEditTextValue(Fixture("PostPageTyped"), caption + " ")); // TikTok keeps the space
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create(caption, string.Empty, TikTokCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.TikTok), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MetadataOutcome.Entered>().VerifiedTitle.ShouldBe(caption);
        adb.TypedText.ShouldBe([caption, " "]);
    }

    [Fact]
    public async Task EnterMetadataAsync_CaptionTypingRejectedAsUnsupportedText_ReturnsPartiallyEnteredWithoutFailing()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("PostPage")); // wait PostPage
        adb.EnqueueHierarchy(Fixture("PostPage")); // tap caption field
        adb.FailNext(nameof(IAdbClient.SendTextAsync), new Error(AdbErrorCodes.UnsupportedText, "Device rejected non-ASCII text."));
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create("Accents: éàç", string.Empty, TikTokCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.TikTok), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var partial = result.Value.ShouldBeOfType<MetadataOutcome.PartiallyEntered>();
        partial.Missing.ShouldBe(["title"]);
    }

    [Fact]
    public async Task EnterMetadataAsync_VisibilityRowUnresolvable_ReturnsEnteredWithNullVisibilityWithoutFailing()
    {
        // The visibility read-back is informational only now (RestrictsVisibility is false): a missing
        // row must not fail metadata entry, and must not trigger any wait/retry loop or extra tap.
        const string caption = "A caption";
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var typedWithoutVisibilityRow = WithoutVisibilityRow(WithEditTextValue(Fixture("PostPage"), caption));
        adb.EnqueueHierarchy(Fixture("EditorWithSound")); // tap Next
        adb.EnqueueHierarchy(Fixture("PostPage")); // wait PostPage
        adb.EnqueueHierarchy(Fixture("PostPage")); // tap caption field
        adb.EnqueueHierarchy(typedWithoutVisibilityRow); // read caption back after typing
        adb.EnqueueHierarchy(typedWithoutVisibilityRow); // visibility-row resolve attempt (misses)
        adb.EnqueueHierarchy(typedWithoutVisibilityRow); // final caption read-back
        var automation = BuildAutomation(adb);
        var metadata = PublishMetadata.Create(caption, string.Empty, TikTokCapabilities.Value).Value;

        var result = await automation.EnterMetadataAsync(new PlatformSession(Serial, Platform.TikTok), metadata, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var entered = result.Value.ShouldBeOfType<MetadataOutcome.Entered>();
        entered.VerifiedTitle.ShouldBe(caption);
        entered.VerifiedVisibility.ShouldBeNull();

        adb.Taps.Count.ShouldBe(2); // Next, caption field: no extra tap or wait for the missing row.
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task NavigateToReviewAsync_PostPageWithCaptionFilled_ReturnsReadyAndTapsNothing()
    {
        var withCaption = WithEditTextValue(Fixture("PostPage"), "A caption");
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(withCaption); // detect
        adb.EnqueueHierarchy(withCaption); // resolve Post button (read-only)
        adb.EnqueueHierarchy(withCaption); // read caption
        var automation = BuildAutomation(adb);

        var result = await automation.NavigateToReviewAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var ready = result.Value.ShouldBeOfType<ReviewReadiness.Ready>();
        ready.ScreenName.ShouldBe(TikTokSelectors.Screens.PostPage);

        // The whole point of this step: it must never tap Post or Drafts.
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task NavigateToReviewAsync_CaptionStillEmpty_ReturnsNotReady()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("PostPage")); // detect
        adb.EnqueueHierarchy(Fixture("PostPage")); // resolve Post button
        adb.EnqueueHierarchy(Fixture("PostPage")); // read caption ("Add description...")
        var automation = BuildAutomation(adb);

        var result = await automation.NavigateToReviewAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<ReviewReadiness.NotReady>();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task SaveDraftAsync_OnReviewScreen_TapsDraftsNotPostAndReportsSavedWhenScreenChanges()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("PostPage")); // detect review screen
        adb.EnqueueHierarchy(Fixture("PostPage")); // resolve Drafts for the tap
        adb.EnqueueActivity(EditorActivity, SplashActivity);
        adb.EnqueueHierarchy(Fixture("Home")); // TikTok leaves the post page
        var automation = BuildAutomation(adb);

        var result = await automation.SaveDraftAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var saved = result.Value.ShouldBeOfType<DraftOutcome.Saved>();
        saved.ScreenAfter.ShouldBe(TikTokSelectors.Screens.Home);
        adb.Taps.Count.ShouldBe(1);

        var review = Fixture("PostPage");
        var drafts = review.AllNodes().Single(n => n.Text == "Drafts");
        var post = review.AllNodes().Single(n => n.Text == "Post");
        drafts.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"tapped {adb.Taps[0]}, expected inside 'Drafts' {drafts.Bounds}");
        post.Bounds.Contains(adb.Taps[0]).ShouldBeFalse("the tap landed on 'Post'");
    }

    [Fact]
    public async Task SaveDraftAsync_NotOnReviewScreen_ReturnsUnverifiedAndTapsNothing()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.SaveDraftAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeOfType<DraftOutcome.Unverified>();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task DetectCurrentScreenAsync_ReturnsWhateverScreenDetectorFinds()
    {
        var adb = new FakeAdbClient { CurrentActivity = SplashActivity };
        adb.EnqueueHierarchy(Fixture("Home"));
        var automation = BuildAutomation(adb);

        var result = await automation.DetectCurrentScreenAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Name.ShouldBe(TikTokSelectors.Screens.Home);
    }

    // ---- TikTok 47.1.3 (docs/plan/11-music-failure-continues.md) ----

    [Fact]
    public async Task SelectMusicAsync_TikTok47_1_3_SearchIconLostContentDescription_FallsBackToTabRowPositionAndFindsOcrMatch()
    {
        // M1: the sheet's Search icon (c5k) resolves by content-desc on 46.9.3 but not on 47.1.3 (no
        // text, no content-desc); the id-free tab-row-position fallback must still find and tap it, at
        // the fixture's exact centre (985..1048, 1142..1205) -> (1016,1173). M2: the search screen's
        // EditText id changed ht8 -> hvc, so soundSearch.editText must resolve id-free too. M4: the
        // search-results row scanner geometry is unchanged from 46.9.3.
        const string query = "Atomik Circus Space Conquest";
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueActivity(EditorActivity, ChooseMusicActivity, ChooseMusicActivity);

        adb.EnqueueHierarchy(Fixture47("EditorWithSound")); // tap sound button (reopens the sheet)
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // wait SoundSheet
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // tap Favorites
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // read rows (Favorites) — none match "Space Conquest"
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // tap Recent
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // read rows (Recent)
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // tap For You
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // read rows (For You) — none of the 3 tabs match
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // tap Search: primary contentDesc attempt (fails, M1)
        adb.EnqueueHierarchy(Fixture47("SoundSheet")); // tap Search: id-free tab-row fallback (succeeds)
        adb.EnqueueHierarchy(Fixture47("SoundSearch")); // wait SoundSearch
        adb.EnqueueHierarchy(Fixture47("SoundSearch")); // tap the query field (id-free EditText, M2)
        adb.EnqueueHierarchy(WithEditTextValue(Fixture47("SoundSearch"), query)); // read the typed query back
        adb.EnqueueHierarchy(Fixture47("SoundSearchResults")); // wait SoundSearchResults
        adb.EnqueueHierarchy(Fixture47("SoundSearchResults")); // DumpAsync inside the OCR page loop
        adb.RawScreenshot = FakeAdbClient.SolidRawScreenshot(1080, 2410, new RgbPixel(255, 255, 255));
        adb.EnqueueHierarchy(Fixture47("SoundSheetSelected")); // wait SoundSheet after tapping the checkmark
        adb.EnqueueHierarchy(Fixture47("EditorWithSound")); // wait EditorWithSound (after Back)
        adb.EnqueueHierarchy(Fixture47("EditorWithSound")); // read sound button title

        var recognizer = new FakeScreenTextRecognizer();
        recognizer.Enqueue("Space Conquest", "Atomik Circus", "0:58 • 234 posts");
        recognizer.Enqueue("Interstellar", "Hans Zimmer", "1:00 • 3.4K posts");
        recognizer.Enqueue("Golden Hour", "Theo Vance", "0:45 • 512 posts");
        recognizer.Enqueue("Ocean Breeze", "Mira Tan", "1:00 • 89 posts");
        recognizer.Enqueue("Night Owl", "Kev Solstice", "0:52 • 1.1K posts");
        var automation = BuildAutomation(adb, screenTextRecognizer: recognizer);
        var track = new MusicTrack("t-space-conquest", artist: "Atomik Circus", title: "Space Conquest");
        var selection = MusicSelection.Create(track, MusicSelectionMode.Automatic, query: query);

        var result = await automation.SelectMusicAsync(new PlatformSession(Serial, Platform.TikTok), selection, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var selected = result.Value.ShouldBeOfType<MusicSelectionOutcome.Selected>();
        selected.MatchedLabel.ShouldBe("Space Conquest");

        // Sound button, 3 tabs, the search icon (via the id-free fallback), the query field, the
        // checkmark: 7 taps total — the extra failed content-desc resolution never taps anything.
        adb.Taps.Count.ShouldBe(7);
        adb.Taps[4].ShouldBe(new UiPoint(1016, 1173)); // M1's expected fallback tap point.

        recognizer.Calls.Count.ShouldBe(5);
        recognizer.Calls[0].Region.ShouldBe(new UiBounds(213, 1101, 873, 1316));
        recognizer.Calls[0].MaskRegions.ShouldContain(new UiBounds(236, 1135, 278, 1177));

        var checkBounds = new UiBounds(881, 1167, 1038, 1251);
        adb.Taps.ShouldContain(t => checkBounds.Contains(t));
    }

    [Fact]
    public void TikTok46_9_3And47_1_3_SoundSheetFixtures_BothResolveTheSearchIconToTheSamePoint()
    {
        // M1, without needing the whole OCR pipeline: SelectorResolver.Resolve directly proves both
        // strategies land on the same real icon. 46.9.3 matches on the first (content-desc) strategy;
        // 47.1.3 has no content-desc left, so this only demonstrates *why* the fallback is needed — the
        // id-free fallback itself is proven end-to-end by the OCR test above.
        var catalog = TikTokSelectorCatalogLoader.Load().Value;
        var selector = catalog.GetSelector(TikTokSelectors.SoundSearchButton);

        var resolved469 = Selectors.SelectorResolver.Resolve(selector, Fixture("46.9.3", "SoundSheet"));
        resolved469.ShouldNotBeNull();
        resolved469.Node.Bounds.Center.ShouldBe(new UiPoint(1016, 1168));

        var resolved471 = Selectors.SelectorResolver.Resolve(selector, Fixture47("SoundSheet"));
        resolved471.ShouldBeNull("47.1.3 lost the icon's content description (M1); only the id-free fallback in SoundSheetScreen.TapSearchAsync finds it now.");
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_SoundSheetWithAutoSelectedDrive_DeselectsThenBackReachesEditor()
    {
        // M3/T6: TikTok can auto-select a row ("Drive") just from opening the sheet. Deselect it once
        // (toggle), then Back, then Editor -> BackInEditor.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var soundSheet = Fixture47("SoundSheet");
        var deselected = WithoutSelectedSoundRow(soundSheet);
        adb.EnqueueHierarchy(soundSheet); // detect: SoundSheet, "Drive" selected
        adb.EnqueueHierarchy(soundSheet); // ReadRowsAsync (its own dump)
        adb.EnqueueHierarchy(deselected); // detect: SoundSheet, deselected
        adb.EnqueueHierarchy(deselected); // ReadRowsAsync (its own dump)
        adb.EnqueueHierarchy(Fixture("Editor")); // detect: Editor
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();

        adb.Taps.Count.ShouldBe(1);
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);

        var driveRow = soundSheet.AllNodes()
            .First(n => n.ShortResourceId == "vertical_item_music_new_rl" && n.DescendantsAndSelf().Any(c => c.Text == "Drive"));
        driveRow.Bounds.Contains(adb.Taps[0]).ShouldBeTrue($"expected the deselect tap inside the 'Drive' row {driveRow.Bounds}, got {adb.Taps[0]}");
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_SoundSearchResultsThenSoundSheet_PressesBackTwiceThenReachesEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueActivity(ChooseMusicActivity);
        var deselected = WithoutSelectedSoundRow(Fixture47("SoundSheet"));
        adb.EnqueueHierarchy(Fixture47("SoundSearchResults")); // detect: SoundSearchResults
        adb.EnqueueHierarchy(deselected); // detect: SoundSheet, nothing selected
        adb.EnqueueHierarchy(deselected); // ReadRowsAsync (its own dump)
        adb.EnqueueHierarchy(Fixture("Editor")); // detect: Editor
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBe([AndroidKey.Back, AndroidKey.Back]);
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_AlreadyOnEditor_ReturnsImmediatelyWithNoActionTaken()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        adb.EnqueueHierarchy(Fixture("Editor"));
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_SoundStillAttachedAfterOneReopen_ReturnsBackInEditorWithSound()
    {
        // The editor is reopened via the sound button exactly once; if EditorWithSound is detected
        // again afterwards, the sound is reported rather than retried indefinitely.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var editorWithSound = Fixture("EditorWithSound"); // 46.9.3: tv_top_text = "Drive"
        adb.EnqueueHierarchy(editorWithSound); // detect: EditorWithSound (1st time)
        adb.EnqueueHierarchy(editorWithSound); // TapSoundButtonAsync's own dump (reopen)
        adb.EnqueueHierarchy(editorWithSound); // detect: EditorWithSound (2nd time, still attached)
        adb.EnqueueHierarchy(editorWithSound); // ReadSoundButtonTitleAsync's own dump
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldBe("Drive");

        adb.Taps.Count.ShouldBe(1); // the single reopen tap (the sound button)
        adb.PressedKeys.ShouldBeEmpty(); // never Back on Editor/EditorWithSound
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_DeselectTapDoesNotStick_PressesBackInsteadOfRetappingThenReportsSoundAfterOneReopen()
    {
        // A phone where the deselect tap only toggles the preview, not the real selection (unverified
        // on 47.1.3): re-tapping a row that reads selected right after a deselect attempt would just
        // toggle it back on, looping until the action bound fails the run. At most one deselect tap per
        // sheet visit — if the row still reads selected right after one, press Back instead; the
        // existing "reopen once" path on EditorWithSound then gives exactly one more try before
        // reporting the sound is still attached.
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var soundSheet = Fixture47("SoundSheet"); // "Drive" selected; the tap never actually clears it
        var editorWithSound = Fixture("EditorWithSound"); // 46.9.3: tv_top_text = "Drive"

        adb.EnqueueHierarchy(soundSheet); // detect: SoundSheet, "Drive" selected (visit 1)
        adb.EnqueueHierarchy(soundSheet); // ReadRowsAsync -> tap row (deselect attempt 1)
        adb.EnqueueHierarchy(soundSheet); // detect: SoundSheet, "Drive" still selected
        adb.EnqueueHierarchy(soundSheet); // ReadRowsAsync -> already tried once this visit -> Back
        adb.EnqueueHierarchy(editorWithSound); // detect: EditorWithSound (1st time)
        adb.EnqueueHierarchy(editorWithSound); // TapSoundButtonAsync's own dump (reopen)
        adb.EnqueueHierarchy(soundSheet); // detect: SoundSheet, "Drive" selected (visit 2, fresh)
        adb.EnqueueHierarchy(soundSheet); // ReadRowsAsync -> tap row (deselect attempt 2)
        adb.EnqueueHierarchy(soundSheet); // detect: SoundSheet, "Drive" still selected
        adb.EnqueueHierarchy(soundSheet); // ReadRowsAsync -> already tried once this visit -> Back
        adb.EnqueueHierarchy(editorWithSound); // detect: EditorWithSound (2nd time, already reopened)
        adb.EnqueueHierarchy(editorWithSound); // ReadSoundButtonTitleAsync's own dump
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        var withSound = result.Value.ShouldBeOfType<MusicPickerExit.BackInEditorWithSound>();
        withSound.SoundLabel.ShouldBe("Drive");

        // 5 actions total (2 deselect taps, 2 Backs, 1 reopen tap) — comfortably within the 6-action
        // bound; never a 3rd deselect tap on either visit.
        adb.Taps.Count.ShouldBe(3);
        adb.PressedKeys.ShouldBe([AndroidKey.Back, AndroidKey.Back]);

        var driveRow = soundSheet.AllNodes()
            .First(n => n.ShortResourceId == "vertical_item_music_new_rl" && n.DescendantsAndSelf().Any(c => c.Text == "Drive"));
        var rowTaps = adb.Taps.Where(t => driveRow.Bounds.Contains(t)).ToList();
        rowTaps.Count.ShouldBe(2); // exactly two row taps — one per sheet visit, never a retry within the same visit.
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_UnknownScreen_ReturnsFailureWithoutPressingAnything()
    {
        var adb = new FakeAdbClient { CurrentActivity = SplashActivity };
        adb.EnqueueHierarchy(Fixture("Home"));
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Music.ExitFailed");
        adb.Taps.ShouldBeEmpty();
        adb.PressedKeys.ShouldBeEmpty();
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_VolumeSheet_TapsDoneThenBackNeverPressingBackOnEditor()
    {
        var adb = new FakeAdbClient { CurrentActivity = EditorActivity };
        var volumeSheet = Fixture47("VolumeSheet");
        var deselected = WithoutSelectedSoundRow(Fixture47("SoundSheet"));
        adb.EnqueueHierarchy(volumeSheet); // detect: VolumeSheet
        adb.EnqueueHierarchy(volumeSheet); // TapDoneAsync's own dump
        adb.EnqueueHierarchy(deselected); // detect: SoundSheet, nothing selected
        adb.EnqueueHierarchy(deselected); // ReadRowsAsync (its own dump)
        adb.EnqueueHierarchy(Fixture("Editor")); // detect: Editor
        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.ShouldBeOfType<MusicPickerExit.BackInEditor>();

        adb.Taps.Count.ShouldBe(1);
        adb.PressedKeys.ShouldBe([AndroidKey.Back]); // Back only on SoundSheet, never on Editor

        var doneButton = volumeSheet.AllNodes().Single(n => n.Text == "Done");
        doneButton.Bounds.Contains(adb.Taps[0]).ShouldBeTrue();
    }

    [Fact]
    public async Task LeaveMusicPickerAsync_NeverLeavesSoundSearchResults_FailsAfterMaxActionsWithoutExceedingBound()
    {
        var adb = new FakeAdbClient { CurrentActivity = ChooseMusicActivity };
        var soundSearchResults = Fixture47("SoundSearchResults");
        for (var i = 0; i < 6; i++)
        {
            adb.EnqueueHierarchy(soundSearchResults);
        }

        var automation = BuildAutomation(adb);

        var result = await automation.LeaveMusicPickerAsync(new PlatformSession(Serial, Platform.TikTok), CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Music.ExitFailed");
        adb.PressedKeys.ShouldBe([AndroidKey.Back, AndroidKey.Back, AndroidKey.Back, AndroidKey.Back, AndroidKey.Back, AndroidKey.Back]);
    }
}
