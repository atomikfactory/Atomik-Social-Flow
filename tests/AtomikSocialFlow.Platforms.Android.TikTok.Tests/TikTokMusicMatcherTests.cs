using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

public sealed class TikTokMusicMatcherTests
{
    private static readonly TikTokMusicMatcher _matcher = new();

    private static MusicCandidate Row(string title, string author) =>
        TikTokSoundRow.Parse(title, author) ?? throw new InvalidOperationException("Test row did not parse.");

    // The real rows recorded under the "For You" tab (tests/Fixtures/tiktok/46.9.3/SoundSheet/hierarchy.xml).
    private static readonly IReadOnlyList<MusicCandidate> _forYouRows =
    [
        Row("Drive", "Atomik Circus · ‎4 posts"),
        Row("Lazy", "dotori sounds · ‎1497 posts"),
        Row("Example User725 - original sound", "Example User725 · ‎1259 posts"),
        Row("Calm Reflections", "Miles Drywood · ‎43.4K posts"),
        Row("Happy Kids", "Kenta Okada · ‎42.8K posts"),
    ];

    [Fact]
    public void Match_ExactTitleAndArtist_Selects()
    {
        var track = new MusicTrack("t1", artist: "Atomik Circus", title: "Drive");

        var result = _matcher.Match(track, _forYouRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Drive");
        selected.Candidate.Channel.ShouldBe("Atomik Circus");
        selected.Score.ShouldBeGreaterThanOrEqualTo(0.85);
    }

    [Fact]
    public void Match_UnrelatedTrack_ReturnsNotFound()
    {
        var track = new MusicTrack("t2", artist: "Someone Else Entirely", title: "A Completely Different Song");

        var result = _matcher.Match(track, _forYouRows);

        result.ShouldBeOfType<MatchResult.NotFound>();
    }

    [Fact]
    public void Match_NoCandidates_ReturnsNotFoundWithEmptyList()
    {
        var track = new MusicTrack("t3", artist: "Someone", title: "Something");

        var result = _matcher.Match(track, []);

        var notFound = result.ShouldBeOfType<MatchResult.NotFound>();
        notFound.Candidates.ShouldBeEmpty();
    }

    [Fact]
    public void Match_DiacriticsInCatalogArtist_StillMatchesPlainCandidateArtist()
    {
        var candidates = new[] { Row("Session Live", "Adela · ‎1 post") };
        var track = new MusicTrack("t4", artist: "Adéla", title: "Session Live");

        var result = _matcher.Match(track, candidates);

        result.ShouldBeOfType<MatchResult.Selected>();
    }

    [Fact]
    public void Match_TwoCandidatesWithinMarginAboveThreshold_ReturnsAmbiguous()
    {
        var track = new MusicTrack("t5", artist: "Same Artist", title: "Same Title");
        var candidates = new[]
        {
            Row("Same Title", "Same Artist · ‎1 post"),
            Row("Same Title (Cover)", "Same Artist · ‎2 posts"),
        };

        var result = _matcher.Match(track, candidates);

        result.ShouldBeOfType<MatchResult.Ambiguous>();
    }

    [Fact]
    public void Match_AliasCoversCandidateTitle_MatchesEvenWhenPrimaryTitleDoesNot()
    {
        var track = new MusicTrack("t6", artist: "Atomik Circus", title: "Official Catalog Title", aliases: ["Drive"]);

        var result = _matcher.Match(track, _forYouRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Drive");
    }

    // Truncated-title prefix matching (docs/tiktok-automation.md's OCR search fallback,
    // TikTokSoundSearchResultRow): TikTok's UI (and the OCR reading it) cuts a long title short with an
    // ellipsis mid-word, e.g. "Godzilla Appears [Terror Of M" for the real title "Godzilla Appears
    // (Terror Of Mechagodzilla)". Candidates below come from TikTokSoundSearchResultRow.Parse, matching
    // what SelectMusicAsync's OCR fallback actually hands the matcher.
    [Fact]
    public void Match_CandidateTitleTruncatedMidWord_StillSelectsTheFullCatalogTitle()
    {
        var candidate = TikTokSoundSearchResultRow.Parse(
            [Recognized("Godzilla Appears"), Recognized("[Terror Of M..."), Recognized("Akira Ifukube"), Recognized("00:34 • 2.8K posts")])!;
        var track = new MusicTrack("t7", artist: "Akira Ifukube", title: "Godzilla Appears [Terror Of Mechagodzilla]");

        var result = _matcher.Match(track, [candidate]);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.ShouldBe(candidate);
    }

    [Fact]
    public void Match_CandidateTitleTruncatedToASingleLetter_StillSelects()
    {
        // The most aggressive real-world truncation observed: only "M" survives before the ellipsis.
        var candidate = new MusicCandidate("Terror Of M, Akira Ifukube", "Terror Of M", "Akira Ifukube");
        var track = new MusicTrack("t8", artist: "Akira Ifukube", title: "Terror Of Mechagodzilla");

        var result = _matcher.Match(track, [candidate]);

        result.ShouldBeOfType<MatchResult.Selected>();
    }

    [Fact]
    public void Match_TruncatedPrefixMismatchesPartway_DoesNotSelect()
    {
        // The candidate's last word ("Of") is not a prefix of the query's corresponding word
        // ("Mechagodzilla") — a genuine truncation never disagrees on an earlier word like this. The
        // artist matches exactly, so if the truncation check wrongly credited the title a full 1.0
        // here, the combined score would cross the selection threshold; it must not.
        var candidate = new MusicCandidate("Terror Of, Akira Ifukube", "Terror Of", "Akira Ifukube");
        var track = new MusicTrack("t9", artist: "Akira Ifukube", title: "Terror Mechagodzilla");

        var result = _matcher.Match(track, [candidate]);

        result.ShouldBeOfType<MatchResult.NotFound>();
    }

    [Fact]
    public void Match_CandidateLongerThanQuery_IsNotTreatedAsATruncatedPrefix()
    {
        // A candidate with *more* words than the query cannot be "query, truncated" — ordinary overlap
        // scoring applies (and here it correctly still finds a confident match on the shared words).
        var candidate = new MusicCandidate("Godzilla Theme Extended Mix, Akira Ifukube", "Godzilla Theme Extended Mix", "Akira Ifukube");
        var track = new MusicTrack("t10", artist: "Akira Ifukube", title: "Godzilla Theme");

        var result = _matcher.Match(track, [candidate]);

        result.ShouldBeOfType<MatchResult.Selected>();
    }

    private static RecognizedTextLine Recognized(string text) => new(text, default);
}
