namespace AtomikSocialFlow.Domain.Tests;

public sealed class PublishMetadataTests
{
    private static readonly PlatformCapabilities _capabilities = new(
        Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: false,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: VideoConstraintsTests.YouTubeShorts);

    [Fact]
    public void Create_EmptyTitle_ReturnsError()
    {
        var result = PublishMetadata.Create(string.Empty, "desc", _capabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Metadata.TitleEmpty");
    }

    [Fact]
    public void Create_WhitespaceOnlyTitle_ReturnsError()
    {
        var result = PublishMetadata.Create("   ", "desc", _capabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Metadata.TitleEmpty");
    }

    [Fact]
    public void Create_TitleAtMaxLength_Accepted()
    {
        var title = new string('a', 100);

        var result = PublishMetadata.Create(title, "desc", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Title.ShouldBe(title);
    }

    [Fact]
    public void Create_TitleOverMaxLength_ReturnsError()
    {
        var title = new string('a', 101);

        var result = PublishMetadata.Create(title, "desc", _capabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Metadata.TitleTooLong");
    }

    [Fact]
    public void Create_DescriptionAtMaxLength_Accepted()
    {
        var description = new string('b', 5000);

        var result = PublishMetadata.Create("title", description, _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe(description);
    }

    [Fact]
    public void Create_DescriptionOverMaxLength_ReturnsError()
    {
        var description = new string('b', 5001);

        var result = PublishMetadata.Create("title", description, _capabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Metadata.DescriptionTooLong");
    }

    [Fact]
    public void Create_TitleAndDescriptionWithSurroundingWhitespace_Trims()
    {
        var result = PublishMetadata.Create("  My Title  ", "  My description  ", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Title.ShouldBe("My Title");
        result.Value.Description.ShouldBe("My description");
    }

    [Fact]
    public void Create_DescriptionWithCrLf_NormalizesToLf()
    {
        var result = PublishMetadata.Create("Title", "Line one\r\nLine two\r\nLine three", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe("Line one\nLine two\nLine three");
    }

    [Fact]
    public void Create_NullDescription_TreatedAsEmpty()
    {
        var result = PublishMetadata.Create("Title", null, _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe(string.Empty);
    }

    [Fact]
    public void Create_DescriptionWithLoneCarriageReturn_NormalizesToLf()
    {
        // The WinUI multi-line TextBox writes a lone '\r' for Enter, never "\r\n" (docs/plan/10, F2).
        var result = PublishMetadata.Create("Title", "Line one\rLine two\rLine three", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe("Line one\nLine two\nLine three");
    }

    [Fact]
    public void Create_DescriptionWithMixedCrLfAndLoneCr_NormalizesBothToLf()
    {
        var result = PublishMetadata.Create("Title", "Line one\r\nLine two\rLine three", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe("Line one\nLine two\nLine three");
    }

    [Fact]
    public void Create_DescriptionWithEmDashAndEmoji_PreservedVerbatim()
    {
        var result = PublishMetadata.Create("Title", "Café — ça marche 🎸", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe("Café — ça marche 🎸");
    }
}
