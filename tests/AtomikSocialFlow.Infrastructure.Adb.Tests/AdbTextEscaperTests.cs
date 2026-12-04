using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using FsCheck;
using FsCheck.Xunit;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class AdbTextEscaperTests
{
    [Fact]
    public void Escape_PlainWord_IsUnchanged()
    {
        var result = AdbTextEscaper.Escape("hello");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(1);
        result.Value[0].ShouldBe(["hello"]);
    }

    [Fact]
    public void Escape_Space_BecomesPercentS()
    {
        var result = AdbTextEscaper.Escape("hello world");

        result.Value.Single().Single().ShouldBe("hello%sworld");
    }

    [Theory]
    [InlineData("&", "\\&")]
    [InlineData("$", "\\$")]
    [InlineData(";", "\\;")]
    [InlineData("'", "\\'")]
    public void Escape_ShellMetacharacter_IsBackslashEscaped(string input, string expected)
    {
        var result = AdbTextEscaper.Escape(input);

        result.Value.Single().Single().ShouldBe(expected);
    }

    [Fact]
    public void Escape_MultilineText_SplitsIntoOneEntryPerLine()
    {
        var result = AdbTextEscaper.Escape("Title\nDescription line");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Count.ShouldBe(2);
        result.Value[0].Single().ShouldBe("Title");
        result.Value[1].Single().ShouldBe("Description%sline");
    }

    [Fact]
    public void Escape_BlankLine_YieldsNoChunksForThatLine()
    {
        var result = AdbTextEscaper.Escape("a\n\nb");

        result.Value.Count.ShouldBe(3);
        result.Value[1].ShouldBeEmpty();
    }

    [Fact]
    public void Escape_LineLongerThan200Chars_ChunksAtMax200()
    {
        var line = new string('a', 250);

        var result = AdbTextEscaper.Escape(line);

        var chunks = result.Value.Single();
        chunks.Count.ShouldBe(2);
        chunks[0].Length.ShouldBe(200);
        chunks[1].Length.ShouldBe(50);
    }

    [Fact]
    public void Escape_NonAsciiCharacter_ReturnsUnsupportedText()
    {
        var result = AdbTextEscaper.Escape("Atomík");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.UnsupportedText);
    }

    [Property(MaxTest = 200)]
    public bool Escape_ThenUnescape_RoundTripsForPrintableAsciiWithoutNewline(NonEmptyArray<char> chars)
    {
        var text = new string(chars.Get.Select(ToPrintableAsciiNoNewline).ToArray());

        var result = AdbTextEscaper.Escape(text);
        if (result.IsFailure)
        {
            return false;
        }

        var reconstructed = string.Concat(result.Value.Select(line => string.Concat(line.Select(AdbTextEscaper.Unescape))));
        return reconstructed == text;
    }

    // Maps any char into the printable ASCII range 0x20..0x7E (space through '~'), which is exactly
    // the range Escape accepts (newlines are excluded so lines don't get split for this property).
    private static char ToPrintableAsciiNoNewline(char c) => (char)(0x20 + (((int)c & 0x7FFF) % (0x7E - 0x20 + 1)));
}
