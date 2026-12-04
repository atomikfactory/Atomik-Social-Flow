namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

public sealed class SoundResultRowTests
{
    [Fact]
    public void Parse_SimpleRow_SplitsTitleChannelDuration()
    {
        var candidate = SoundResultRow.Parse("Crowd Noise, atomik circus, 45 seconds, Play a preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Crowd Noise");
        candidate.Channel.ShouldBe("atomik circus");
    }

    [Fact]
    public void Parse_TitleContainingCommas_KeepsThemInTitle()
    {
        var candidate = SoundResultRow.Parse("Atomik Circus (2004) Con Vanessa Paradis - Trailer, Nuovissimo Millefilm 2, 1 minute, Play a preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Atomik Circus (2004) Con Vanessa Paradis - Trailer");
        candidate.Channel.ShouldBe("Nuovissimo Millefilm 2");
    }

    [Fact]
    public void Parse_TappedRowWithStopThePreviewSuffix_StillParses()
    {
        var candidate = SoundResultRow.Parse("Atomik Circus (2004) Trailer, Smeagol, 1 minute, Stop the preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Atomik Circus (2004) Trailer");
        candidate.Channel.ShouldBe("Smeagol");
    }

    [Fact]
    public void Parse_MissingPreviewSuffix_ReturnsNull()
    {
        SoundResultRow.Parse("Not a real row").ShouldBeNull();
    }

    [Fact]
    public void Parse_TooFewSegments_ReturnsNull()
    {
        SoundResultRow.Parse("Title, Play a preview").ShouldBeNull();
    }

    // Hardware run 2026-09-22 (docs/plan/07-youtube-ui-survey.md S15): rows for popular tracks carry a
    // trailing "<count> Shorts" usage segment between the duration and the preview suffix. Before this
    // fix the usage segment was mistaken for the duration, shifting channel/title by one.
    [Fact]
    public void Parse_RowWithShortsUsageCount_SkipsUsageSegmentAndFindsRealDuration()
    {
        var candidate = SoundResultRow.Parse("Nicole Kidman, ADÉLA, 1 minute, 9.5K Shorts, Play a preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Nicole Kidman");
        candidate.Channel.ShouldBe("ADÉLA");
    }

    [Fact]
    public void Parse_RealSoundSearchResultsRowWithShortsUsageCount_ParsesCorrectly()
    {
        // Real row recorded in tests/Fixtures/youtube/21.37.42/SoundSearchResults/hierarchy.xml.
        var candidate = SoundResultRow.Parse("September, Earth, Wind & Fire, 1 minute, 159K Shorts, Play a preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("September, Earth");
        candidate.Channel.ShouldBe("Wind & Fire");
    }

    [Fact]
    public void Parse_DurationSpanningTwoSegments_JoinsBothIntoTheDroppedDuration()
    {
        // Real row: "1 minute, 30 seconds" is itself comma-separated, in addition to the "<count> Shorts"
        // usage segment; both must be recognised and dropped so channel/title are found correctly.
        var candidate = SoundResultRow.Parse("misery., pupsies, 1 minute, 30 seconds, 2M Shorts, Play a preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("misery.");
        candidate.Channel.ShouldBe("pupsies");
    }

    [Fact]
    public void Parse_ShortsUsageCountWithCommaBeforeChannel_TreatsSegmentImmediatelyBeforeDurationAsChannel()
    {
        // Real row: "Post Malone, Swae Lee" (two credited artists) is not a single "channel" segment, so
        // parsing from the right (title may contain ", ") takes only "Swae Lee" as channel and folds
        // "Post Malone" into the title. This is a known limitation (docs/youtube-automation.md).
        var candidate = SoundResultRow.Parse("Sunflower (Spider-Man: Into the Spider-Verse), Post Malone, Swae Lee, 1 minute, 1M Shorts, Play a preview");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Sunflower (Spider-Man: Into the Spider-Verse), Post Malone");
        candidate.Channel.ShouldBe("Swae Lee");
    }
}
