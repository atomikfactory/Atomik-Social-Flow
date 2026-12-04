using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class ShellCommandRendererTests
{
    [Fact]
    public void QuoteToken_PlainToken_IsLeftBare()
    {
        ShellCommandRenderer.QuoteToken("input").ShouldBe("input");
    }

    [Theory]
    [InlineData(' ')]
    [InlineData('$')]
    [InlineData('&')]
    [InlineData(';')]
    [InlineData('|')]
    [InlineData('`')]
    [InlineData('\'')]
    public void QuoteToken_TokenWithMetacharacter_IsSingleQuoted(char metacharacter)
    {
        var token = $"a{metacharacter}b";

        var quoted = ShellCommandRenderer.QuoteToken(token);

        quoted.ShouldStartWith("'");
        quoted.ShouldEndWith("'");
    }

    [Fact]
    public void QuoteToken_DollarSignSurvivesInsideSingleQuotes()
    {
        // S1: the '$' in an inner-class component name must reach the device shell unescaped by
        // quoting, since single quotes preserve every character literally.
        const string component = "com.google.android.youtube/.app.honeycomb.Shell$HomeActivity";

        var quoted = ShellCommandRenderer.QuoteToken(component);

        quoted.ShouldBe($"'{component}'");
        ReferenceShellTokenizer.Tokenize(quoted).ShouldBe([component]);
    }

    [Fact]
    public void QuoteToken_EmbeddedSingleQuote_EscapedAsQuoteBackslashQuoteQuote()
    {
        var quoted = ShellCommandRenderer.QuoteToken("it's");

        quoted.ShouldBe("'it'\\''s'");
        ReferenceShellTokenizer.Tokenize(quoted).ShouldBe(["it's"]);
    }

    [Fact]
    public void QuoteToken_EmptyToken_RendersAsEmptyQuotes()
    {
        ShellCommandRenderer.QuoteToken(string.Empty).ShouldBe("''");
    }

    [Fact]
    public void RenderArguments_MixOfPlainAndSpecialTokens_QuotesOnlyWhatsNeeded()
    {
        var command = ShellCommand.FromArguments("am", "start", "-n", "com.example/.Main Activity");

        var rendered = ShellCommandRenderer.RenderArguments(command);

        rendered.ShouldBe(["am", "start", "-n", "'com.example/.Main Activity'"]);
    }

    [Property(MaxTest = 200)]
    public bool RenderCommandLine_RoundTripsThroughReferenceTokenizer(NonEmptyArray<string> rawTokens)
    {
        var tokens = rawTokens.Get.Select(SanitizeToken).Where(t => t.Length > 0).ToArray();
        if (tokens.Length == 0)
        {
            return true;
        }

        var command = ShellCommand.FromArguments(tokens);
        var rendered = ShellCommandRenderer.RenderCommandLine(command);
        var tokenizedBack = ReferenceShellTokenizer.Tokenize(rendered);

        return tokenizedBack.SequenceEqual(tokens);
    }

    // Restricts FsCheck's freely-generated strings to non-empty printable-ASCII tokens (still able to
    // contain any mix of shell metacharacters), which is the input space ShellCommand.FromArguments accepts.
    private static string SanitizeToken(string raw)
    {
        var mapped = raw.Select(c => (char)(0x21 + (Math.Abs(c) % (0x7E - 0x21 + 1)))).ToArray();
        return new string(mapped);
    }
}
