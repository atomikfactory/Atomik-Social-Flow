using System.Text.RegularExpressions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

/// <summary>
/// AC-I equivalent of AC-Y1: every recorded fixture is detected as exactly its (mapped) screen with
/// confidence &gt;= 0.8, and no other screen scores &gt;= 0.5. "EditorWithAudio" maps to
/// <see cref="InstagramSelectors.Screens.Editor" /> (docs/plan/09-tiktok-instagram.md I5: Instagram's
/// editor shows no readable difference once music is added); "AudioVolumeCardAdjusted" maps to
/// <see cref="InstagramSelectors.Screens.AudioVolumeCard" /> (same card, a different slider reading);
/// "ShareScreenTyped" maps to <see cref="InstagramSelectors.Screens.ShareScreen" /> (same screen, the
/// caption already typed and the one-time NUX sheet dismissed).
/// </summary>
public sealed class InstagramScreenDetectionFixtureTests
{
    private static readonly IReadOnlyDictionary<string, string> _fixtureToScreen = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["EditorWithAudio"] = InstagramSelectors.Screens.Editor,
        ["AudioVolumeCardAdjusted"] = InstagramSelectors.Screens.AudioVolumeCard,
        ["ShareScreenTyped"] = InstagramSelectors.Screens.ShareScreen,

        // Pixel 11 Pro, 448.0.0.52.84 (2026-09-23): the same share screen while the caption is edited in place, scrolled
        // to its Audience row, and after Close Friends was chosen; the picker with Close Friends selected.
        ["ShareScreenCaptionEditing"] = InstagramSelectors.Screens.ShareScreen,
        ["ShareScreenScrolled"] = InstagramSelectors.Screens.ShareScreen,
        ["ShareScreenCloseFriends"] = InstagramSelectors.Screens.ShareScreen,
        ["AudiencePickerCloseFriends"] = InstagramSelectors.Screens.AudiencePicker,
    };

    private static readonly string _fixturesRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "instagram");

    /// <summary>Every (Instagram version, screen folder) pair under <c>tests/Fixtures/instagram</c>.</summary>
    public static IEnumerable<object[]> FixtureFolders() =>
        Directory.GetDirectories(_fixturesRoot)
            .SelectMany(versionDir => Directory.GetDirectories(versionDir)
                .Select(dir => new object[] { Path.GetFileName(versionDir), Path.GetFileName(dir) }));

    [Theory]
    [MemberData(nameof(FixtureFolders))]
    public void Detect_EveryFixture_MatchesItsMappedScreenConfidentlyAndNothingElseAmbiguously(string appVersion, string fixtureFolder)
    {
        var expectedScreen = _fixtureToScreen.GetValueOrDefault(fixtureFolder, fixtureFolder);
        var catalog = InstagramSelectorCatalogLoader.Load().Value;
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
