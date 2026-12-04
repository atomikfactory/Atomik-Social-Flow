using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Tests;

public sealed class UiDriverTests
{
    private const string Serial = "ABCDEF01234567";

    private static UiHierarchy Hierarchy(params UiNode[] topLevelChildren)
    {
        var root = new UiNode(0, "hierarchy", "", "", "", "", default, false, true, false, false, false, false, false, topLevelChildren);
        return new UiHierarchy(root, 0, rawXml: "<hierarchy/>");
    }

    private static UiNode Node(string resourceId = "", string text = "", string contentDesc = "", bool clickable = true) =>
        new(0, "android.widget.TextView", "pkg", resourceId, text, contentDesc, new UiBounds(0, 0, 100, 40), clickable, true, false, false, false, false, false, []);

    private static SelectorCatalog Catalog(string json) => SelectorCatalog.Parse(json).Value;

    private static UiDriver BuildDriver(FakeAdbClient adb, FakeClock clock, SelectorCatalog catalog) =>
        new(adb, clock, catalog, Serial, NullLogger<UiDriver>.Instance);

    [Fact]
    public async Task TapAsync_ForbiddenSelector_ThrowsBeforeAnyAdbCall()
    {
        var adb = new FakeAdbClient();
        var catalog = Catalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "details.uploadButton": { "forbidden": true, "strategies": [{ "resourceId": "upload_bottom_button" }] } },
              "screens": {}
            }
            """);
        var driver = BuildDriver(adb, new FakeClock(), catalog);

        await Should.ThrowAsync<ForbiddenActionException>(() => driver.TapAsync("details.uploadButton", CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task DumpAsync_UiNotIdleTwice_RetriesAndSucceedsOnThirdAttempt()
    {
        var adb = new FakeAdbClient();
        adb.EnqueueUiNotIdle(2);
        var expected = Hierarchy(Node(resourceId: "a"));
        adb.EnqueueHierarchy(expected);
        var clock = new FakeClock();
        var driver = BuildDriver(adb, clock, Catalog("""{"schemaVersion":1,"app":"test","selectors":{},"screens":{}}"""));

        var result = await driver.DumpAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(expected);
        clock.Delays.Count.ShouldBe(2);
        clock.Delays.ShouldAllBe(d => d == TimeSpan.FromMilliseconds(500));
    }

    [Fact]
    public async Task DumpAsync_UiNotIdleThreeTimes_FailsAfterExhaustingRetries()
    {
        var adb = new FakeAdbClient();
        adb.EnqueueUiNotIdle(3);
        var driver = BuildDriver(adb, new FakeClock(), Catalog("""{"schemaVersion":1,"app":"test","selectors":{},"screens":{}}"""));

        var result = await driver.DumpAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UiNotIdle);
    }

    [Fact]
    public async Task TypeIntoAsync_ReadBackMismatch_ReturnsVerificationFailed()
    {
        var adb = new FakeAdbClient();
        var catalog = Catalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "details.caption": { "strategies": [{ "className": "android.widget.EditText" }] } },
              "screens": {}
            }
            """);
        var fieldBeforeTyping = Hierarchy(new UiNode(
            0, "android.widget.EditText", "pkg", "", "", "", new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []));
        var fieldAfterTypingWrong = Hierarchy(new UiNode(
            0, "android.widget.EditText", "pkg", "", "unexpected text", "", new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []));
        adb.EnqueueHierarchy(fieldBeforeTyping); // dump inside TapAsync
        adb.EnqueueHierarchy(fieldAfterTypingWrong); // dump inside the read-back
        var driver = BuildDriver(adb, new FakeClock(), catalog);

        var result = await driver.TypeIntoAsync("details.caption", "expected text", replaceExisting: true, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.VerificationFailed);
        adb.TypedText.ShouldBe(["expected text"]);
    }

    [Fact]
    public async Task TypeIntoAsync_ReadBackMatches_Succeeds()
    {
        var adb = new FakeAdbClient();
        var catalog = Catalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "details.caption": { "strategies": [{ "className": "android.widget.EditText" }] } },
              "screens": {}
            }
            """);
        var before = Hierarchy(new UiNode(
            0, "android.widget.EditText", "pkg", "", "", "", new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []));
        var after = Hierarchy(new UiNode(
            0, "android.widget.EditText", "pkg", "", "expected text", "", new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []));
        adb.EnqueueHierarchy(before);
        adb.EnqueueHierarchy(after);
        var driver = BuildDriver(adb, new FakeClock(), catalog);

        var result = await driver.TypeIntoAsync("details.caption", "expected text", replaceExisting: true, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.PressedKeyCombinations.ShouldHaveSingleItem();
        adb.PressedKeyCombinations[0].ShouldBe([AndroidKey.CtrlLeft, AndroidKey.A]);
    }

    [Fact]
    public async Task TypeIntoAsync_TextHasLoneCarriageReturnEmDashAndEmoji_ReadBackNormalizedMatches()
    {
        // The WinUI multi-line TextBox writes a lone '\r' for Enter (never "\r\n"); the device reads
        // back "\n"-joined text (what the clipboard-paste helper actually sends) with the em dash and
        // emoji preserved verbatim (docs/plan/10-pixel-11-field-fixes.md, F2).
        var adb = new FakeAdbClient();
        var catalog = Catalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "details.caption": { "strategies": [{ "className": "android.widget.EditText" }] } },
              "screens": {}
            }
            """);
        const string typed = "Café — ça marche\rline two 🎸";
        const string readBack = "Café — ça marche\nline two 🎸";
        var before = Hierarchy(new UiNode(
            0, "android.widget.EditText", "pkg", "", "", "", new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []));
        var after = Hierarchy(new UiNode(
            0, "android.widget.EditText", "pkg", "", readBack, "", new UiBounds(0, 0, 100, 40), true, true, false, false, false, false, false, []));
        adb.EnqueueHierarchy(before);
        adb.EnqueueHierarchy(after);
        var driver = BuildDriver(adb, new FakeClock(), catalog);

        var result = await driver.TypeIntoAsync("details.caption", typed, replaceExisting: true, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task TapAsync_SelectorNotFound_ReturnsFailureWithoutTapping()
    {
        var adb = new FakeAdbClient();
        adb.EnqueueHierarchy(Hierarchy(Node(resourceId: "somethingElse")));
        var catalog = Catalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": { "home.createButton": { "strategies": [{ "contentDesc": "Create" }] } },
              "screens": {}
            }
            """);
        var driver = BuildDriver(adb, new FakeClock(), catalog);

        var result = await driver.TapAsync("home.createButton", CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.SelectorNotFound);
        adb.Taps.ShouldBeEmpty();
    }

    private const string PreviewCatalogJson = """
        {
          "schemaVersion": 1, "app": "test",
          "selectors": {
            "trim.previewTapTarget": { "strategies": [{ "resourceId": "shorts_creation_player_view_container" }] },
            "trim.playButton": { "strategies": [{ "resourceId": "play_button" }] }
          },
          "screens": {}
        }
        """;

    [Fact]
    public async Task PausePreviewIfPresentAsync_HierarchyNotIdle_NoScreenSizeKnown_TapsPointDerivedFromHardcodedFallbackSize()
    {
        // No dump has ever succeeded and `wm size` answers nothing useful (the default shell response is
        // empty), so the fallback point is derived from the hard-coded Pixel 8 size (1080x2400): 50% width,
        // 46% height = (540, 1104).
        var adb = new FakeAdbClient();
        adb.EnqueueUiNotIdle(1);
        var driver = BuildDriver(adb, new FakeClock(), Catalog(PreviewCatalogJson));

        var result = await driver.PausePreviewIfPresentAsync("trim.previewTapTarget", "trim.playButton", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.Taps.ShouldBe([new UiPoint(540, 1104)]);
        adb.CallLog.Count(c => c.Operation == nameof(IAdbClient.DumpUiHierarchyAsync)).ShouldBe(1);
    }

    [Fact]
    public async Task PausePreviewIfPresentAsync_HierarchyNotIdle_NoScreenSizeKnown_ReadsWmSizeAndDerivesFallbackPointFromIt()
    {
        var adb = new FakeAdbClient { ShellResponder = _ => new ShellResult(0, "Physical size: 720x1600\n", string.Empty, TimeSpan.Zero) };
        adb.EnqueueUiNotIdle(1);
        var driver = BuildDriver(adb, new FakeClock(), Catalog(PreviewCatalogJson));

        var result = await driver.PausePreviewIfPresentAsync("trim.previewTapTarget", "trim.playButton", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        // 50% of 720 = 360; 46% of 1600 = 736.
        adb.Taps.ShouldBe([new UiPoint(360, 736)]);
        adb.CallLog.ShouldContain(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync));
    }

    [Fact]
    public async Task PausePreviewIfPresentAsync_HierarchyNotIdle_UsesScreenSizeFromAnEarlierSuccessfulDump()
    {
        // A prior successful dump (any earlier step in a real run) recorded the device's real screen size;
        // that is preferred over reading `wm size` again.
        var adb = new FakeAdbClient();
        var fullScreenNode = new UiNode(
            0, "android.widget.FrameLayout", "pkg", "", "", "", new UiBounds(0, 0, 800, 1800), false, true, false, false, false, false, false, []);
        adb.EnqueueHierarchy(Hierarchy(fullScreenNode));
        adb.EnqueueUiNotIdle(1);
        var driver = BuildDriver(adb, new FakeClock(), Catalog(PreviewCatalogJson));

        var initialDump = await driver.DumpAsync(CancellationToken.None);
        initialDump.IsSuccess.ShouldBeTrue();

        var result = await driver.PausePreviewIfPresentAsync("trim.previewTapTarget", "trim.playButton", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        // 50% of 800 = 400; 46% of 1800 = 828.
        adb.Taps.ShouldBe([new UiPoint(400, 828)]);
        adb.CallLog.ShouldNotContain(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync));
    }

    [Fact]
    public async Task PausePreviewIfPresentAsync_PreviewPlaying_TapsPreviewContainer()
    {
        var adb = new FakeAdbClient();
        var container = new UiNode(0, "android.widget.FrameLayout", "pkg", "com.google.android.youtube:id/shorts_creation_player_view_container", "", "Video preview. Tap to play.", new UiBounds(123, 373, 956, 1854), true, true, false, false, false, false, false, []);
        adb.EnqueueHierarchy(Hierarchy(container));
        var driver = BuildDriver(adb, new FakeClock(), Catalog(PreviewCatalogJson));

        var result = await driver.PausePreviewIfPresentAsync("trim.previewTapTarget", "trim.playButton", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.Taps.ShouldBe([container.Bounds.Center]);
    }

    [Fact]
    public async Task PausePreviewIfPresentAsync_PausedIndicatorVisible_DoesNotTap()
    {
        var adb = new FakeAdbClient();
        var playButton = new UiNode(0, "android.widget.ImageView", "pkg", "com.google.android.youtube:id/play_button", "", "Play Video", new UiBounds(455, 1029, 623, 1197), false, true, false, false, false, false, false, []);
        var container = new UiNode(0, "android.widget.FrameLayout", "pkg", "com.google.android.youtube:id/shorts_creation_player_view_container", "", "Video preview. Tap to play.", new UiBounds(123, 373, 956, 1854), true, true, false, false, false, false, false, [playButton]);
        adb.EnqueueHierarchy(Hierarchy(container));
        var driver = BuildDriver(adb, new FakeClock(), Catalog(PreviewCatalogJson));

        var result = await driver.PausePreviewIfPresentAsync("trim.previewTapTarget", "trim.playButton", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task WaitForAnyScreenAsync_SecondCandidateShowing_ReturnsThatScreen()
    {
        var adb = new FakeAdbClient { CurrentActivity = "com.example/.Main" };
        adb.EnqueueHierarchy(Hierarchy(Node(resourceId: "pkg:id/alertTitle", text: "Continue your draft video?", clickable: false)));
        var catalog = Catalog("""
            {
              "schemaVersion": 1, "app": "test",
              "selectors": {
                "home.createButton": { "strategies": [{ "contentDesc": "Create" }] },
                "draft.title": { "strategies": [{ "resourceId": "alertTitle", "textRegex": "^Continue your draft" }] }
              },
              "screens": {
                "Home": { "requiredSelectors": ["home.createButton"], "anySelectors": [] },
                "DraftPrompt": { "requiredSelectors": ["draft.title"], "anySelectors": [] }
              }
            }
            """);
        var driver = BuildDriver(adb, new FakeClock(), catalog);

        var result = await driver.WaitForAnyScreenAsync(["Home", "DraftPrompt"], TimeSpan.FromSeconds(5), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.Name.ShouldBe("DraftPrompt");
    }

    [Fact]
    public async Task HideKeyboardIfShownAsync_KeyboardShown_PressesBack()
    {
        var adb = new FakeAdbClient { ShellResponder = _ => new ShellResult(0, "mInputShown=true", string.Empty, TimeSpan.Zero) };
        var driver = BuildDriver(adb, new FakeClock(), Catalog("""{"schemaVersion":1,"app":"test","selectors":{},"screens":{}}"""));

        var result = await driver.HideKeyboardIfShownAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.PressedKeys.ShouldBe([AndroidKey.Back]);
    }

    [Fact]
    public async Task HideKeyboardIfShownAsync_KeyboardHidden_DoesNotPressBack()
    {
        var adb = new FakeAdbClient { ShellResponder = _ => new ShellResult(0, "mInputShown=false", string.Empty, TimeSpan.Zero) };
        var driver = BuildDriver(adb, new FakeClock(), Catalog("""{"schemaVersion":1,"app":"test","selectors":{},"screens":{}}"""));

        var result = await driver.HideKeyboardIfShownAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.PressedKeys.ShouldBeEmpty();
    }
}
