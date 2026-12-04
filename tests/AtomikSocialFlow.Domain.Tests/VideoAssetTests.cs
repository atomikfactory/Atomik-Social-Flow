namespace AtomikSocialFlow.Domain.Tests;

public sealed class VideoAssetTests
{
    private static VideoAsset Make(int width, int height) =>
        new("C:\\vids\\a.mp4", "a.mp4", 1024, TimeSpan.FromSeconds(10), width, height, "mp4");

    [Fact]
    public void Orientation_TallerThanWide_IsPortrait()
    {
        Make(1080, 1920).Orientation.ShouldBe(VideoOrientation.Portrait);
    }

    [Fact]
    public void Orientation_WiderThanTall_IsLandscape()
    {
        Make(1920, 1080).Orientation.ShouldBe(VideoOrientation.Landscape);
    }

    [Fact]
    public void Orientation_EqualDimensions_IsSquare()
    {
        Make(1000, 1000).Orientation.ShouldBe(VideoOrientation.Square);
    }

    [Fact]
    public void AspectRatio_1080By1920_ReducesTo9By16()
    {
        var asset = Make(1080, 1920);

        asset.AspectRatio.Width.ShouldBe(9);
        asset.AspectRatio.Height.ShouldBe(16);
    }

    [Fact]
    public void Constructor_NonPositiveWidth_Throws()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Make(0, 100));
    }

    [Fact]
    public void Constructor_StoresRawFacts()
    {
        var asset = Make(1080, 1920);

        asset.FilePath.ShouldBe("C:\\vids\\a.mp4");
        asset.FileName.ShouldBe("a.mp4");
        asset.SizeBytes.ShouldBe(1024);
        asset.Duration.ShouldBe(TimeSpan.FromSeconds(10));
        asset.Container.ShouldBe("mp4");
    }
}

public sealed class ValidationIssueTests
{
    [Fact]
    public void Constructor_StoresCodeMessageSeverity()
    {
        var issue = new ValidationIssue("Video.NotVertical", "Video is not vertical.", ValidationSeverity.Warning);

        issue.Code.ShouldBe("Video.NotVertical");
        issue.Severity.ShouldBe(ValidationSeverity.Warning);
    }
}

public sealed class VideoValidatorTests
{
    private static readonly VideoConstraints _constraints = VideoConstraintsTests.YouTubeShorts;

    private static VideoAsset MakeValid() =>
        new("C:\\vids\\short.mp4", "short.mp4", 1_000_000, TimeSpan.FromSeconds(30), 1080, 1920, "mp4");

    [Fact]
    public void Validate_ValidVerticalMp4_IsValidWithNoIssues()
    {
        var result = VideoValidator.Validate(MakeValid(), _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeTrue();
        result.Errors.ShouldBeEmpty();
        result.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public void Validate_FileDoesNotExist_IsInvalidWithNotFoundError()
    {
        var result = VideoValidator.Validate(MakeValid(), _constraints, fileExists: false, isReadable: false);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(i => i.Code == "Video.NotFound");
    }

    [Fact]
    public void Validate_FileNotReadable_IsInvalidWithNotReadableError()
    {
        var result = VideoValidator.Validate(MakeValid(), _constraints, fileExists: true, isReadable: false);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(i => i.Code == "Video.NotReadable");
    }

    [Fact]
    public void Validate_UnsupportedContainer_IsInvalidWithContainerError()
    {
        var asset = new VideoAsset("C:\\v.avi", "v.avi", 1000, TimeSpan.FromSeconds(5), 1080, 1920, "avi");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(i => i.Code == "Video.UnsupportedContainer");
    }

    [Fact]
    public void Validate_DurationOverMax_IsInvalidWithDurationError()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(200), 1080, 1920, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeFalse();
        result.Errors.ShouldContain(i => i.Code == "Video.DurationExceeded");
    }

    [Fact]
    public void Validate_FileSizeOverMax_IsValidWithFileTooLargeWarning()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", _constraints.MaxFileSizeBytes + 1, TimeSpan.FromSeconds(5), 1080, 1920, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeTrue();
        result.Errors.ShouldBeEmpty();
        result.Warnings.ShouldContain(i => i.Code == "Video.FileTooLarge" && i.Severity == ValidationSeverity.Warning);
    }

    [Fact]
    public void Validate_ShortSideBelowMinimum_IsValidWithTooSmallWarning()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(5), 100, 200, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeTrue();
        result.Errors.ShouldBeEmpty();
        result.Warnings.ShouldContain(i => i.Code == "Video.TooSmall" && i.Severity == ValidationSeverity.Warning);
    }

    [Fact]
    public void Validate_LandscapeWhenVerticalRequired_IsValidWithWarning()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(5), 1920, 1080, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeTrue();
        result.Warnings.ShouldContain(i => i.Code == "Video.NotVertical" && i.Severity == ValidationSeverity.Warning);
    }

    // Gap tests (A6): boundary values for the two warning-only rules, proving the comparisons are
    // strict (">"/"<") rather than off-by-one ">="/"<=", at exactly the configured limits.
    [Fact]
    public void Validate_FileSizeExactlyAtMax_HasNoFileTooLargeWarning()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", _constraints.MaxFileSizeBytes, TimeSpan.FromSeconds(5), 1080, 1920, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.Warnings.ShouldNotContain(i => i.Code == "Video.FileTooLarge");
    }

    [Fact]
    public void Validate_ShortSideExactlyAtMinimum_HasNoTooSmallWarning()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(5), _constraints.MinShortSide, 1920, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.Warnings.ShouldNotContain(i => i.Code == "Video.TooSmall");
    }

    [Fact]
    public void Validate_ShortSideOnePixelBelowMinimum_HasTooSmallWarning()
    {
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(5), _constraints.MinShortSide - 1, 1920, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.Warnings.ShouldContain(i => i.Code == "Video.TooSmall");
    }

    [Fact]
    public void Validate_MultipleWarningRulesViolated_ReturnsAllOfThemAndStaysValid()
    {
        // A landscape, undersized, oversized file all at once: proves the rules are independent
        // (not short-circuited) and all still surface as warnings, not errors.
        var asset = new VideoAsset(
            "C:\\v.mp4", "v.mp4", _constraints.MaxFileSizeBytes + 1, TimeSpan.FromSeconds(5),
            1000, _constraints.MinShortSide - 1, "mp4");

        var result = VideoValidator.Validate(asset, _constraints, fileExists: true, isReadable: true);

        result.IsValid.ShouldBeTrue();
        result.Errors.ShouldBeEmpty();
        var codes = result.Warnings.Select(w => w.Code).ToList();
        codes.Count.ShouldBe(3);
        codes.ShouldContain("Video.FileTooLarge");
        codes.ShouldContain("Video.TooSmall");
        codes.ShouldContain("Video.NotVertical");
    }
}
