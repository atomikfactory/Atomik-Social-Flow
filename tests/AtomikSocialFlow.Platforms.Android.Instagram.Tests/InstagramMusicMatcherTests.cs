using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

public sealed class InstagramMusicMatcherTests
{
    private static readonly InstagramMusicMatcher _matcher = new();

    private static MusicCandidate Row(string contentDescription) =>
        InstagramTrackRow.Parse(contentDescription) ?? throw new InvalidOperationException("Test row did not parse.");

    // Real rows recorded for the "circus" audio browser/search (docs/plan/09-tiktok-instagram.md I2-I3).
    private static readonly IReadOnlyList<MusicCandidate> _circusRows =
    [
        Row("Select track Congratz by atomik circus,1 reel,3:43"),
        Row("Select track Mirage by atomik circus,1 reel,4:01"),
        Row("Select track Notre Projet by atomik circus,0 reels,3:35"),
        Row("Select track STILL DRE (SHILOHS VERSION) by shilohrodriguez,1.7M reels,0:54"),
        Row("Select track Bow and Bass (Auld Lang Syne) by atomik circus,0 reels,2:30"),
        Row("Select track Skyline by atomik circus,2 reels,3:18"),
        Row("Select track Circus by Banda Cucamonga,4:31"),
        Row("Select track Circo by Sílvio Opeck,1:14"),
    ];

    [Fact]
    public void Match_QueryForUnrelatedSong_DoesNotMatchOtherAtomikCircusRowsByArtistNameAlone()
    {
        var track = new MusicTrack("t1", artist: "atomik circus", title: "My Song");

        var result = _matcher.Match(track, _circusRows);

        result.ShouldBeOfType<MatchResult.NotFound>();
    }

    [Fact]
    public void Match_CongratzRow_MatchesArtistAndTitleExactly()
    {
        var track = new MusicTrack("t2", artist: "atomik circus", title: "Congratz");

        var result = _matcher.Match(track, _circusRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Congratz");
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
    public void Match_DiacriticsInCandidateArtist_StillMatchesUnaccentedCatalogArtist()
    {
        var track = new MusicTrack("t4", artist: "Silvio Opeck", title: "Circo");

        var result = _matcher.Match(track, _circusRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Circo");
    }

    [Fact]
    public void Match_PunctuationAndFeatDecoration_DoesNotPreventMatch()
    {
        var candidates = new[] { Row("Select track Song Title (Official Video) [HD] by Some Artist feat. Someone Else,3:00") };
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
            Row("Select track Same Title by Same Artist,1:00"),
            Row("Select track Same Title by Same Artist (Cover),1:00"),
        };

        var result = _matcher.Match(track, candidates);

        result.ShouldBeOfType<MatchResult.Ambiguous>();
    }

    [Fact]
    public void Match_AliasCoversCandidateTitle_MatchesEvenWhenPrimaryTitleDoesNot()
    {
        var track = new MusicTrack("t7", artist: "atomik circus", title: "Official Catalog Title", aliases: ["Congratz"]);

        var result = _matcher.Match(track, _circusRows);

        var selected = result.ShouldBeOfType<MatchResult.Selected>();
        selected.Candidate.Title.ShouldBe("Congratz");
    }
}
