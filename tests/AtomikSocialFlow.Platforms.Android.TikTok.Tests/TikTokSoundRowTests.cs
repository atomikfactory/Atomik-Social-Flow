namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

public sealed class TikTokSoundRowTests
{
    [Fact]
    public void Parse_RealRowFromSoundSheetFixture_SplitsTitleAndArtist()
    {
        // Real row recorded in tests/Fixtures/tiktok/46.9.3/SoundSheet/hierarchy.xml: the middle dot
        // is U+00B7, immediately followed by a left-to-right mark U+200E before the post count.
        var candidate = TikTokSoundRow.Parse("Drive", "Atomik Circus · ‎4 posts");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Drive");
        candidate.Channel.ShouldBe("Atomik Circus");
    }

    [Fact]
    public void Parse_AnotherRealRow_ParsesArtistWithLargePostCount()
    {
        var candidate = TikTokSoundRow.Parse("Calm Reflections", "Miles Drywood · ‎43.4K posts");

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Calm Reflections");
        candidate.Channel.ShouldBe("Miles Drywood");
    }

    [Fact]
    public void Parse_MissingAuthor_ReturnsNull()
    {
        // "example_user - original sound" (an own-original-sound row, T4) carries no tv_author node.
        TikTokSoundRow.Parse("example_user - original sound", null).ShouldBeNull();
    }

    [Fact]
    public void Parse_BlankAuthor_ReturnsNull()
    {
        TikTokSoundRow.Parse("Some Title", "   ").ShouldBeNull();
    }

    [Fact]
    public void Parse_MissingTitle_ReturnsNull()
    {
        TikTokSoundRow.Parse(null, "Some Artist · ‎1 post").ShouldBeNull();
    }

    [Fact]
    public void Parse_AuthorWithoutSeparator_UsesWholeTextAsArtist()
    {
        var candidate = TikTokSoundRow.Parse("Some Title", "Some Artist");

        candidate.ShouldNotBeNull();
        candidate.Channel.ShouldBe("Some Artist");
    }

    [Fact]
    public void Parse_LabelCombinesTitleAndRawAuthorText()
    {
        var candidate = TikTokSoundRow.Parse("Drive", "Atomik Circus · ‎4 posts");

        candidate.ShouldNotBeNull();
        candidate.Label.ShouldBe("Drive, Atomik Circus · ‎4 posts");
    }
}
