using System.Text.RegularExpressions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

/// <summary>
/// AC-Y1: every recorded fixture is detected as exactly its (mapped) screen with confidence >= 0.8,
/// and no other screen scores >= 0.5. Several fixture folders are recordings of the *same* screen at
/// a different moment (typed text, a tapped row, an adjusted slider) and are expected to detect as
/// their base screen — that mapping is documented in <see cref="_fixtureToScreen" /> below.
/// </summary>
public sealed class ScreenDetectionFixtureTests
{
    /// <summary>Fixture folder name -&gt; the catalog screen it must be detected as. A fixture whose
    /// folder name does not appear here is expected to map to a screen of the same name.</summary>
    private static readonly IReadOnlyDictionary<string, string> _fixtureToScreen = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["DescriptionEditorTyped"] = YouTubeSelectors.Screens.DescriptionEditor,
        ["SoundSearchTyped"] = YouTubeSelectors.Screens.SoundSearch,
        ["SoundResultTapped"] = YouTubeSelectors.Screens.SoundSearchResults,
        ["UploadDetailsCaptionTyped"] = YouTubeSelectors.Screens.UploadDetails,
        ["VolumeSheetAdjusted"] = YouTubeSelectors.Screens.VolumeSheet,

        // Pixel 11 Pro (2026-09-23, survey S22): the editor YouTube opened straight after gallery Next, with no trim screen.
        ["ShortsEditorPixel11NoTrim"] = YouTubeSelectors.Screens.ShortsEditor,

        // FR-14 (docs/plan/09 §5.3, survey S20): recorded 2026-09-22 evening, YouTube 21.37.47. The picker's
        // rows carry no text or checked state, so "Public selected" and "Private selected" dump identically
        // (the tree never changes; only the screenshot pixels the automation reads do) and both map to the
        // same catalog screen.
        ["VisibilityPickerPrivate"] = YouTubeSelectors.Screens.VisibilityPicker,

        // The details screen recorded after Back from the visibility picker: description already filled (the
        // row's height is grown) and "Show more" already gone, so it scores identically to the confirmed
        // review screen — the same state EnterMetadataAsync leaves the phone in once FR-14's visibility check
        // has passed.
        ["UploadDetailsPrivate"] = YouTubeSelectors.Screens.UploadDetailsReadyForReview,

        // YouTube 21.47.483 (2026-12-03, docs/plan/12 S32-S41).
        ["ShortsEditorNoTrim"] = YouTubeSelectors.Screens.ShortsEditor,
        ["EditorCloseSheet"] = YouTubeSelectors.Screens.DiscardEditsPrompt,

        // The details screen after a schedule was set: the visibility row's "Scheduled" caption is drawn but not in the tree
        // (NAF row), so it dumps like the plain details screen.
        ["UploadDetailsScheduled"] = YouTubeSelectors.Screens.UploadDetails,

        // The picker with "Schedule" expanded: only the date field's content-desc (the current value) tells these two apart.
        ["VisibilityPickerScheduleExpanded"] = YouTubeSelectors.Screens.VisibilityPickerSchedule,
        ["VisibilityPickerScheduled"] = YouTubeSelectors.Screens.VisibilityPickerSchedule,
        ["ScheduleDatePickerSelected"] = YouTubeSelectors.Screens.ScheduleDatePicker,
        ["ScheduleTimePickerTextKeyboard"] = YouTubeSelectors.Screens.ScheduleTimePickerText,
        ["ScheduleTimePickerFilled"] = YouTubeSelectors.Screens.ScheduleTimePickerText,
    };

    private static readonly string _fixturesRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube");

    /// <summary>Every (YouTube version, screen folder) pair under <c>tests/Fixtures/youtube</c>; new
    /// recordings for a newer app version are covered automatically.</summary>
    public static IEnumerable<object[]> FixtureFolders() =>
        Directory.GetDirectories(_fixturesRoot)
            .SelectMany(versionDir => Directory.GetDirectories(versionDir)
                .Select(dir => new object[] { Path.GetFileName(versionDir), Path.GetFileName(dir) }));

    [Theory]
    [MemberData(nameof(FixtureFolders))]
    public void Detect_EveryFixture_MatchesItsMappedScreenConfidentlyAndNothingElseAmbiguously(string appVersion, string fixtureFolder)
    {
        var expectedScreen = _fixtureToScreen.GetValueOrDefault(fixtureFolder, fixtureFolder);
        var catalog = YouTubeSelectorCatalogLoader.Load().Value;
        var fixtureDir = Path.Combine(_fixturesRoot, appVersion, fixtureFolder);
        var hierarchy = FixtureLoader.LoadHierarchy(Path.Combine(fixtureDir, "hierarchy.xml"));
        var activity = ParseResumedActivity(Path.Combine(fixtureDir, "activity.txt"));

        var allScores = ScreenDetector.DetectAll(catalog, hierarchy, activity);
        var describeAll = string.Join(", ", allScores.OrderByDescending(s => s.Confidence).Select(s => $"{s.Name}={s.Confidence:0.00}"));

        var detected = allScores.MaxBy(s => s.Confidence)!;

        detected.Name.ShouldBe(expectedScreen, $"fixture '{fixtureFolder}' scores: {describeAll}");
        detected.Confidence.ShouldBeGreaterThanOrEqualTo(0.8, $"fixture '{fixtureFolder}' scores: {describeAll}");

        foreach (var screen in allScores)
        {
            if (!string.Equals(screen.Name, expectedScreen, StringComparison.Ordinal))
            {
                screen.Confidence.ShouldBeLessThan(0.5, $"fixture '{fixtureFolder}' unexpectedly scores {screen.Confidence:0.00} on screen '{screen.Name}'.");
            }
        }
    }

    private static string ParseResumedActivity(string activityTextPath)
    {
        var text = File.ReadAllText(activityTextPath);
        var match = Regex.Match(text, @"ResumedActivity:\s*ActivityRecord\{\S+\s+u\d+\s+(\S+)\s+t\d+\}");
        if (!match.Success)
        {
            throw new InvalidOperationException($"Could not parse a resumed activity out of '{activityTextPath}'.");
        }

        return match.Groups[1].Value;
    }
}
