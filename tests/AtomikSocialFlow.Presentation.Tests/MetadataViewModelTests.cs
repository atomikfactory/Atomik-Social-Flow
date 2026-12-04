using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

/// <summary>Covers <see cref="MetadataViewModel" />'s union rules for a multi-platform selection
/// (docs/plan/09-tiktok-instagram.md §5.1): the Title box only for a description-capable platform
/// (YouTube), the Caption/Description box always, the strictest remaining-characters count, and
/// per-platform-prefixed errors — plus <see cref="MetadataViewModel.BuildFor" /> shaping
/// <see cref="PublishMetadata" /> per platform.</summary>
public sealed class MetadataViewModelTests
{
    private sealed class FakeRegistry(params PlatformCapabilities[] capabilities) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            new Error("Platform.NotRegistered", "not registered");

        public IReadOnlyList<PlatformCapabilities> All() => capabilities;
    }

    private static readonly PlatformCapabilities _youTube = new(
        Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: false,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: new VideoConstraints(["mp4"], TimeSpan.FromSeconds(180), 2_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true));

    // Caption-only capabilities (Instagram-shaped): a single caption field, stored as "Title".
    private static readonly PlatformCapabilities _instagram = new(
        Platform.Instagram,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: false,
        SupportsDrafts: true,
        SupportsManualReview: true,
        TitleMaxLength: 2200,
        DescriptionMaxLength: 0,
        VideoConstraints: new VideoConstraints(["mp4"], TimeSpan.FromSeconds(90), 4_000_000_000, 720, AspectRatio.FromDimensions(9, 16), true));

    private static readonly PlatformCapabilities _tikTok = _instagram with { Platform = Platform.TikTok, TitleMaxLength = 4000 };

    private static (MetadataViewModel Metadata, PlatformSelectionViewModel PlatformSelection) Make(params PlatformCapabilities[] capabilities)
    {
        var platformSelection = new PlatformSelectionViewModel(
            new FakeRegistry(capabilities.Length == 0 ? [_youTube] : capabilities), new FakeSettingsStore());
        var vm = new MetadataViewModel(new SetMetadataUseCase(), platformSelection);
        return (vm, platformSelection);
    }

    // ---- Single platform selected (docs/plan/09 §5.1: reduces to the old single-platform shape) ----

    [Fact]
    public void YouTubeAlone_ShowsTitleAndDescriptionLabels()
    {
        var (vm, _) = Make(_youTube);

        vm.ShowsTitle.ShouldBeTrue();
        vm.TitleLabel.ShouldBe("Title");
        vm.DescriptionLabel.ShouldBe("Description");
        vm.TitleRemaining.ShouldBe(100);
        vm.DescriptionRemaining.ShouldBe(5000);
    }

    [Fact]
    public void YouTubeAlone_EmptyTitle_IsInvalidWithTitleError()
    {
        var (vm, _) = Make(_youTube);

        vm.IsValid.ShouldBeFalse();
        vm.TitleError.ShouldNotBeNull();
    }

    [Fact]
    public void YouTubeAlone_ValidTitle_ClearsErrorAndIsValid()
    {
        var (vm, _) = Make(_youTube);

        vm.Title = "My Short";

        vm.TitleError.ShouldBeNull();
        vm.IsValid.ShouldBeTrue();
        vm.TitleRemaining.ShouldBe(100 - "My Short".Length);
    }

    [Fact]
    public void YouTubeAlone_TitleOverLimit_IsInvalidWithError()
    {
        var (vm, _) = Make(_youTube);

        vm.Title = new string('a', 101);

        vm.TitleError.ShouldNotBeNull();
        vm.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void YouTubeAlone_DescriptionOverLimit_IsInvalidWithUnprefixedError()
    {
        var (vm, _) = Make(_youTube);
        vm.Title = "OK";

        vm.Description = new string('a', 5001);

        vm.DescriptionErrors.ShouldBe(["Description exceeds 5000 characters."]);
        vm.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void YouTubeAlone_DescriptionAtLimit_IsValid()
    {
        var (vm, _) = Make(_youTube);
        vm.Title = "OK";

        vm.Description = new string('a', 5000);

        vm.DescriptionErrors.ShouldBeEmpty();
        vm.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void YouTubeAlone_EmptyDescription_IsValid_DescriptionIsOptional()
    {
        var (vm, _) = Make(_youTube);
        vm.Title = "OK";

        vm.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void CaptionOnlyPlatformAlone_HidesTitleBox_UsesCaptionAsTheOnlyField()
    {
        var (vm, _) = Make(_instagram);

        vm.ShowsTitle.ShouldBeFalse();
        vm.DescriptionLabel.ShouldBe("Caption");
        vm.TitleRemaining.ShouldBe(0);
        vm.DescriptionRemaining.ShouldBe(2200);
    }

    [Fact]
    public void CaptionOnlyPlatformAlone_EmptyCaption_IsInvalidWithUnprefixedError()
    {
        var (vm, _) = Make(_instagram);

        vm.IsValid.ShouldBeFalse();
        vm.DescriptionErrors.ShouldBe(["Caption cannot be empty."]);
    }

    [Fact]
    public void CaptionOnlyPlatformAlone_ValidCaption_IsValid()
    {
        var (vm, _) = Make(_instagram);

        vm.Description = "A caption with #hashtags";

        vm.IsValid.ShouldBeTrue();
        vm.DescriptionErrors.ShouldBeEmpty();
    }

    [Fact]
    public void CaptionOnlyPlatformAlone_CaptionOverLimit_IsInvalidWithUnprefixedError()
    {
        var (vm, _) = Make(_instagram);

        vm.Description = new string('a', 2201);

        vm.DescriptionErrors.ShouldBe(["Caption exceeds 2200 characters."]);
    }

    [Fact]
    public void SwitchingFromYouTubeToACaptionOnlyPlatform_HidesTitleAndRelabelsToCaption()
    {
        var (vm, platformSelection) = Make(_youTube, _instagram);
        vm.ShowsTitle.ShouldBeTrue();

        platformSelection.SelectPlatform(Platform.Instagram);

        vm.ShowsTitle.ShouldBeFalse();
        vm.DescriptionLabel.ShouldBe("Caption");
        vm.DescriptionRemaining.ShouldBe(2200);
    }

    // ---- Several platforms selected (docs/plan/09 §5.1 union rules) ----

    [Fact]
    public void YouTubeAndInstagram_ShowsTitleBox_AndLabelsTheSecondFieldCaption()
    {
        var (vm, platformSelection) = Make(_youTube, _instagram);
        platformSelection.SelectAllPlatforms();

        vm.ShowsTitle.ShouldBeTrue("YouTube (selected) needs a distinct title");
        vm.DescriptionLabel.ShouldBe("Caption", "several platforms are selected");
    }

    [Fact]
    public void YouTubeAndInstagram_CaptionField_MustSatisfyBoth_EmptyFailsInstagramOnly()
    {
        var (vm, platformSelection) = Make(_youTube, _instagram);
        platformSelection.SelectAllPlatforms();
        vm.Title = "My Short";

        // Empty: fine for YouTube's optional description, but Instagram's caption doubles as its
        // title and cannot be empty.
        vm.IsValid.ShouldBeFalse();
        vm.DescriptionErrors.ShouldBe(["Instagram: caption cannot be empty."]);
    }

    [Fact]
    public void YouTubeAndInstagram_CaptionField_StrictestRemainingIsInstagrams()
    {
        var (vm, platformSelection) = Make(_youTube, _instagram);
        platformSelection.SelectAllPlatforms();

        // YouTube's description allows 5000, Instagram's caption allows 2200: the counter shows the
        // strictest (smallest) remaining count among the selected platforms.
        vm.DescriptionRemaining.ShouldBe(2200);
    }

    [Fact]
    public void YouTubeAndInstagram_CaptionOverInstagramsLimitOnly_ProducesOnePrefixedError()
    {
        var (vm, platformSelection) = Make(_youTube, _instagram);
        platformSelection.SelectAllPlatforms();
        vm.Title = "My Short";

        vm.Description = new string('a', 2201); // over Instagram's 2200, under YouTube's 5000

        vm.DescriptionErrors.ShouldBe(["Instagram: caption exceeds 2,200 characters."]);
        vm.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void AllThreePlatforms_CaptionOverEveryLimit_ProducesOnePrefixedErrorPerPlatform_InRegistryOrder()
    {
        var (vm, platformSelection) = Make(_youTube, _instagram, _tikTok);
        platformSelection.SelectAllPlatforms();
        vm.Title = "My Short";

        vm.Description = new string('a', 5001); // exceeds all three platforms' limits

        vm.DescriptionErrors.ShouldBe([
            "YouTube: description exceeds 5,000 characters.",
            "Instagram: caption exceeds 2,200 characters.",
            "TikTok: caption exceeds 4,000 characters.",
        ]);
    }

    [Fact]
    public void InstagramAndTikTok_NeitherSupportsDescription_TitleBoxStaysHidden()
    {
        var (vm, platformSelection) = Make(_instagram, _tikTok);
        platformSelection.SelectAllPlatforms();

        vm.ShowsTitle.ShouldBeFalse();
        vm.DescriptionLabel.ShouldBe("Caption");
    }

    [Fact]
    public void InstagramAndTikTok_ValidCaption_IsValidForBoth()
    {
        var (vm, platformSelection) = Make(_instagram, _tikTok);
        platformSelection.SelectAllPlatforms();

        vm.Description = "A caption both platforms accept";

        vm.IsValid.ShouldBeTrue();
        vm.DescriptionErrors.ShouldBeEmpty();
    }

    // ---- Build / BuildFor (per-platform PublishMetadata) ----

    [Fact]
    public void Build_WhenValid_ReturnsPublishMetadataForTheSelectedPlatform()
    {
        var (vm, _) = Make(_youTube);
        vm.Title = "My Short";
        vm.Description = "Description";

        var metadata = vm.Build();

        metadata.ShouldNotBeNull();
        metadata!.Title.ShouldBe("My Short");
        metadata.Description.ShouldBe("Description");
    }

    [Fact]
    public void Build_WhenInvalid_ReturnsNull()
    {
        var (vm, _) = Make(_youTube);

        vm.Build().ShouldBeNull();
    }

    [Fact]
    public void BuildFor_YouTube_UsesTitleAndDescription()
    {
        var (vm, _) = Make(_youTube, _instagram);
        vm.Title = "My Short";
        vm.Description = "A caption/description";

        var metadata = vm.BuildFor(_youTube);

        metadata.ShouldNotBeNull();
        metadata!.Title.ShouldBe("My Short");
        metadata.Description.ShouldBe("A caption/description");
    }

    [Fact]
    public void BuildFor_CaptionOnlyPlatform_UsesTheCaptionAsItsTitle_WithEmptyDescription()
    {
        var (vm, _) = Make(_youTube, _instagram);
        vm.Title = "My Short";
        vm.Description = "A caption for Instagram";

        var metadata = vm.BuildFor(_instagram);

        metadata.ShouldNotBeNull();
        metadata!.Title.ShouldBe("A caption for Instagram");
        metadata.Description.ShouldBe(string.Empty);
    }

    [Fact]
    public void BuildFor_CaptionOnlyPlatform_EmptyCaption_ReturnsNull()
    {
        var (vm, _) = Make(_youTube, _instagram);
        vm.Title = "My Short"; // Instagram never reads this

        vm.BuildFor(_instagram).ShouldBeNull();
    }
}
