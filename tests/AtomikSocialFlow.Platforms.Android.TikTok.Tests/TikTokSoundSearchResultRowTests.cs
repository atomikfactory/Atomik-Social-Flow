using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

public sealed class TikTokSoundSearchResultRowTests
{
    private static RecognizedTextLine Line(string text) => new(text, default);

    // Real OCR output recorded from the search results screenshot (docs/tiktok-automation.md's OCR
    // search fallback): row 0, three lines (title, artist, duration+posts).
    [Fact]
    public void Parse_TitleArtistAndDurationLine_IgnoresDurationLine()
    {
        var candidate = TikTokSoundSearchResultRow.Parse(
            [Line("Godzilla"), Line("Atomik Circus"), Line("01:00 • 1 post")]);

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Godzilla");
        candidate.Channel.ShouldBe("Atomik Circus");
    }

    // Real OCR output, row 1: a long title wraps across two OCR lines, cut short with an ellipsis.
    [Fact]
    public void Parse_TitleWrappedAcrossTwoLines_JoinsThemAndStripsTrailingEllipsis()
    {
        var candidate = TikTokSoundSearchResultRow.Parse(
            [Line("Godzilla Appears"), Line("[Terror Of M..."), Line("Akira Ifukube"), Line("00:34 • 2.8K posts")]);

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Godzilla Appears [Terror Of M");
        candidate.Channel.ShouldBe("Akira Ifukube");
    }

    [Fact]
    public void Parse_UnicodeEllipsis_IsStripped()
    {
        var candidate = TikTokSoundSearchResultRow.Parse([Line("Godzilla Title / [Godzilla…"), Line("Akira Ifukube")]);

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Godzilla Title / [Godzilla");
    }

    [Fact]
    public void Parse_NoDurationLine_StillParsesTitleAndArtist()
    {
        var candidate = TikTokSoundSearchResultRow.Parse([Line("Godzilla!"), Line("Alexandre Desplat")]);

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Godzilla!");
        candidate.Channel.ShouldBe("Alexandre Desplat");
    }

    [Fact]
    public void Parse_OnlyOneLine_ReturnsNull()
    {
        TikTokSoundSearchResultRow.Parse([Line("Godzilla")]).ShouldBeNull();
    }

    [Fact]
    public void Parse_NoLines_ReturnsNull()
    {
        TikTokSoundSearchResultRow.Parse([]).ShouldBeNull();
    }

    [Fact]
    public void Parse_OnlyTitleAndDurationLine_ReturnsNull()
    {
        // The duration line is dropped, leaving only one content line (no artist) — not enough to match against.
        TikTokSoundSearchResultRow.Parse([Line("Godzilla"), Line("01:00 • 1 post")]).ShouldBeNull();
    }

    [Fact]
    public void Parse_BlankLinesAreIgnored()
    {
        var candidate = TikTokSoundSearchResultRow.Parse(
            [Line("Godzilla"), Line("   "), Line("Atomik Circus"), Line("01:00 • 1 post")]);

        candidate.ShouldNotBeNull();
        candidate.Title.ShouldBe("Godzilla");
        candidate.Channel.ShouldBe("Atomik Circus");
    }

    [Fact]
    public void Parse_LabelCombinesTitleAndArtist()
    {
        var candidate = TikTokSoundSearchResultRow.Parse([Line("Godzilla"), Line("Atomik Circus"), Line("01:00 • 1 post")]);

        candidate.ShouldNotBeNull();
        candidate.Label.ShouldBe("Godzilla, Atomik Circus");
    }
}
