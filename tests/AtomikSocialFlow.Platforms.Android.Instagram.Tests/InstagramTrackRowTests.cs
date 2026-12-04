namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

public sealed class InstagramTrackRowTests
{
    // Real row recorded in tests/Fixtures/instagram/447.0.0.55.81/AudioBrowser/hierarchy.xml.
    [Fact]
    public void Parse_BrowseRowWithSingularReelCount_SplitsTitleAndArtist()
    {
        var candidate = InstagramTrackRow.Parse("Select track Congratz by atomik circus,1 reel,3:43");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Congratz");
        candidate.Channel.ShouldBe("atomik circus");
    }

    [Fact]
    public void Parse_BrowseRowWithZeroReels_StillParses()
    {
        var candidate = InstagramTrackRow.Parse("Select track Notre Projet by atomik circus,0 reels,3:35");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Notre Projet");
        candidate.Channel.ShouldBe("atomik circus");
    }

    [Fact]
    public void Parse_BrowseRowWithLargeReelCountAndTitleContainingParentheses_ParsesCorrectly()
    {
        var candidate = InstagramTrackRow.Parse("Select track STILL DRE (SHILOHS VERSION) by shilohrodriguez,1.7M reels,0:54");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("STILL DRE (SHILOHS VERSION)");
        candidate.Channel.ShouldBe("shilohrodriguez");
    }

    // Real row recorded in tests/Fixtures/instagram/447.0.0.55.81/AudioSearchResults/hierarchy.xml
    // (search results carry no reel count, unlike browse rows).
    [Fact]
    public void Parse_SearchResultRow_HasNoReelCountSegment()
    {
        var candidate = InstagramTrackRow.Parse("Select track Congratz by atomik circus,3:43");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Congratz");
        candidate.Channel.ShouldBe("atomik circus");
    }

    [Fact]
    public void Parse_SearchResultRowMarkedExplicit_StillFindsTitleAndArtist()
    {
        var candidate = InstagramTrackRow.Parse("Select track Some Song by Some Artist,explicit,2:10");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Some Song");
        candidate.Channel.ShouldBe("Some Artist");
    }

    // Real row recorded in tests/Fixtures/instagram/447.0.0.55.81/AudioPreviewBar/hierarchy.xml
    // (audio_bar_select_tap_target): no trailing segments at all.
    [Fact]
    public void Parse_PreviewBarSelectTapTarget_HasNoTrailingSegments()
    {
        var candidate = InstagramTrackRow.Parse("Select track Congratz by atomik circus");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Congratz");
        candidate.Channel.ShouldBe("atomik circus");
    }

    [Fact]
    public void Parse_TitleContainingItsOwnBySeparator_UsesTheLastOneAsTheRealSeparator()
    {
        var candidate = InstagramTrackRow.Parse("Select track Written by Me by Some Artist,3:00");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Written by Me");
        candidate.Channel.ShouldBe("Some Artist");
    }

    [Fact]
    public void Parse_MissingSelectTrackPrefix_ReturnsNull()
    {
        InstagramTrackRow.Parse("Not a real row").ShouldBeNull();
    }

    [Fact]
    public void Parse_MissingBySeparator_ReturnsNull()
    {
        InstagramTrackRow.Parse("Select track Congratz,3:43").ShouldBeNull();
    }

    [Fact]
    public void Parse_LabelPreservedOnTheCandidate()
    {
        const string row = "Select track Congratz by atomik circus,1 reel,3:43";

        var candidate = InstagramTrackRow.Parse(row);

        candidate.ShouldNotBeNull();
        candidate.Label.ShouldBe(row);
    }
}
