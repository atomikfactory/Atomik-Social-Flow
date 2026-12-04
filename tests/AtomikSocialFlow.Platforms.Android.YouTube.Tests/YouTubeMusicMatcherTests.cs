using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

public sealed class YouTubeMusicMatcherTests
{
    private static readonly YouTubeMusicMatcher _matcher = new();

    private static MusicCandidate Row(string contentDescription) =>
        SoundResultRow.Parse(contentDescription) ?? throw new InvalidOperationException("Test row did not parse.");

    // The real rows recorded for the "Atomik Circus" search (docs/plan/07-youtube-ui-survey.md §1 step 9).
    private static readonly IReadOnlyList<MusicCandidate> _atomikCircusSearchRows =
    [
        Row("ATOMIK CIRCUS (2004) Con Vanessa Paradis - Trailer, Nuovissimo Millefilm 2, 1 minute, Play a preview"),
        Row("Atomic Circus Trailer-2004, JOHNNYisMRsexy, 1 minute, Play a preview"),
        Row("Atomik Circus (2004) Trailer, Smeagol, 1 minute, Play a preview"),
        Row("Atomik Circus - Interview Jean Pierre Marielle, Les bonus de tes vieux DVD, 1 minute, Play a preview"),
        Row("Atomik Circus hd, atomix44, 54 seconds, Play a preview"),
        Row("Crowd Noise, atomik circus, 45 seconds, Play a preview"),
        Row("Vanessa Paradis - Atomik Circus (traser 1), VParadisthebest, 55 seconds, Play a preview"),
        Row("misery., pupsies, 1 minute, 30 seconds, Play a preview"),
    ];

    [Fact]
    public void Match_QueryForUnrelatedSong_DoesNotMatchTrailerRowsByArtistNameAlone()
    {
        var track = new MusicTrack("t1", artist: "Atomik Circus", title: "My Song");

        var result = _matcher.Match(track, _atomikCircusSearchRows);

        result.ShouldBeOfType<MatchResult.NotFound>();
    }

    [Fact]
    public void Match_CrowdNoiseRow_MatchesArtistAsChannelAndTitleExactly()
    {
        var track = new MusicTrack("t2", artist: "Atomik Circus", title: "Crowd Noise");

        var result = _matcher.Match(track, _atomikCircusSearchRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Crowd Noise");
        selected.Candidate.Channel.ShouldBe("atomik circus");
        selected.Score.ShouldBeGreaterThanOrEqualTo(0.85);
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
    public void Match_DiacriticsInCandidateChannel_StillMatchesAccentedCatalogArtist()
    {
        var candidates = new[] { Row("Session Live, Adéla, 1 minute, Play a preview") };
        var track = new MusicTrack("t4", artist: "Adela", title: "Session Live");

        var result = _matcher.Match(track, candidates);

        result.ShouldBeOfType<MatchResult.Selected>();
    }

    [Fact]
    public void Match_PunctuationAndFeatDecoration_DoesNotPreventMatch()
    {
        var candidates = new[] { Row("Song Title (Official Video) [HD], Some Artist feat. Someone Else, 3 minutes, Play a preview") };
        var track = new MusicTrack("t5", artist: "Some Artist", title: "Song Title");

        var result = _matcher.Match(track, candidates);

        result.ShouldBeOfType<MatchResult.Selected>();
    }

    [Fact]
    public void Match_TwoCandidatesWithinMarginAboveThreshold_ReturnsAmbiguous()
    {
        var track = new MusicTrack("t6", artist: "Same Artist", title: "Same Title");
        var candidates = new[]
        {
            Row("Same Title, Same Artist, 1 minute, Play a preview"),
            Row("Same Title, Same Artist (Cover), 1 minute, Play a preview"),
        };

        var result = _matcher.Match(track, candidates);

        result.ShouldBeOfType<MatchResult.Ambiguous>();
    }

    [Fact]
    public void Match_AliasCoversCandidateTitle_MatchesEvenWhenPrimaryTitleDoesNot()
    {
        var track = new MusicTrack("t7", artist: "Atomik Circus", title: "Official Catalog Title", aliases: ["Crowd Noise"]);

        var result = _matcher.Match(track, _atomikCircusSearchRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Crowd Noise");
    }
}
