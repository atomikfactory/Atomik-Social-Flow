namespace AtomikSocialFlow.Application.Tests;

public sealed class RemoteFileNameSanitizerTests
{
    [Fact]
    public void Sanitize_AllowedCharacters_AreUnchanged()
    {
        RemoteFileNameSanitizer.Sanitize("My-Video_01.mp4").ShouldBe("My-Video_01.mp4");
    }

    [Fact]
    public void Sanitize_DisallowedCharacters_AreReplacedWithUnderscore()
    {
        var result = RemoteFileNameSanitizer.Sanitize("My Short (final) & más.mp4");

        result.ShouldNotContain(" ");
        result.ShouldNotContain("(");
        result.ShouldNotContain(")");
        result.ShouldNotContain("&");
        result.ShouldNotContain("á");
    }

    [Fact]
    public void Sanitize_ConsecutiveReplacedCharacters_CollapseToSingleUnderscore()
    {
        var result = RemoteFileNameSanitizer.Sanitize("a   b.mp4");

        result.ShouldBe("a_b.mp4");
    }

    [Fact]
    public void BuildUniqueRemoteFileName_SameInputTwice_ProducesDifferentNames()
    {
        var first = RemoteFileNameSanitizer.BuildUniqueRemoteFileName("clip.mp4");
        var second = RemoteFileNameSanitizer.BuildUniqueRemoteFileName("clip.mp4");

        first.ShouldNotBe(second);
    }

    [Fact]
    public void BuildUniqueRemoteFileName_PreservesExtension()
    {
        var result = RemoteFileNameSanitizer.BuildUniqueRemoteFileName("clip.mp4");

        result.ShouldEndWith(".mp4");
    }

    [Fact]
    public void BuildUniqueRemoteFileName_OnlyContainsAllowedCharacters()
    {
        var result = RemoteFileNameSanitizer.BuildUniqueRemoteFileName("My Short (final) & más.mp4");

        result.ShouldAllBe(c => char.IsAsciiLetterOrDigit(c) || c == '.' || c == '_' || c == '-');
    }
}
