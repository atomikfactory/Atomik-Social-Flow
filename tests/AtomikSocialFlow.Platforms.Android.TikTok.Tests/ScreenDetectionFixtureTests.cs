using System.Text.RegularExpressions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

/// <summary>
/// AC-K equivalent of AC-Y1: every recorded fixture is detected as exactly its (mapped) screen with
/// confidence >= 0.8, and no other screen scores >= 0.5. Two fixture folders are recordings of the
/// *same* screen at a different moment and are expected to detect as their base screen (mapping
/// documented in <see cref="_fixtureToScreen" />):
/// <list type="bullet">
/// <item><c>SoundSheetSelected</c> is byte-identical to <c>SoundSheet</c> in the recorded set — the
/// survey's own "Drive" row was already selected (Cut/Add to Favorites icons) inside the very first
/// capture (T6), so there was nothing left to record separately; the two folders parse to the same
/// hierarchy, and <see cref="TikTokAndroidAutomationTests" /> proves the selected-vs-unselected row
/// distinction generically (by scanning for the Cut/Add-to-Favorites icons), not via a second screen.</item>
/// <item><c>PostPageOnlyYou</c> only differs from <c>PostPage</c> by its visibility row's content
/// description (T9 vs T12) and both keep an empty caption field, so both satisfy the same generic
/// <c>PostPage</c> screen definition; the confirmed-visibility text itself is read back directly by
/// <see cref="TikTokAndroidAutomation" />, not through a distinct screen name.</item>
/// <item><c>SoundSearchResultsRows</c> is a second, later recording of the same
/// <see cref="TikTokSelectors.Screens.SoundSearchResults" /> screen (query "Atomik Circus Godzilla"
/// rather than <c>SoundSearchResults</c>' "Atomik Circus Drive") kept specifically because its rows
/// include the "current sound" note-glyph edge case (docs/tiktok-automation.md's OCR search fallback,
/// <c>TikTokSoundSearchRowScannerTests</c>) — the screen-detection contract does not depend on which
/// query or rows are showing, only on the machine-readable parts of the layout.</item>
/// </list>
/// </summary>
public sealed class ScreenDetectionFixtureTests
{
    private static readonly IReadOnlyDictionary<string, string> _fixtureToScreen = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["SoundSheetSelected"] = TikTokSelectors.Screens.SoundSheet,
        ["PostPageOnlyYou"] = TikTokSelectors.Screens.PostPage,
        ["SoundSearchResultsRows"] = TikTokSelectors.Screens.SoundSearchResults,
    };

    private static readonly string _fixturesRoot = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiktok");

    /// <summary>Every (TikTok version, screen folder) pair under <c>tests/Fixtures/tiktok</c>.</summary>
    public static IEnumerable<object[]> FixtureFolders() =>
        Directory.GetDirectories(_fixturesRoot)
            .SelectMany(versionDir => Directory.GetDirectories(versionDir)
                .Select(dir => new object[] { Path.GetFileName(versionDir), Path.GetFileName(dir) }));

    [Theory]
    [MemberData(nameof(FixtureFolders))]
    public void Detect_EveryFixture_MatchesItsMappedScreenConfidentlyAndNothingElseAmbiguously(string appVersion, string fixtureFolder)
    {
        var expectedScreen = _fixtureToScreen.GetValueOrDefault(fixtureFolder, fixtureFolder);
        var catalog = TikTokSelectorCatalogLoader.Load().Value;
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
