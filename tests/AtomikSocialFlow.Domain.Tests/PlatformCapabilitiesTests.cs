namespace AtomikSocialFlow.Domain.Tests;

public static class VideoConstraintsTests
{
    public static VideoConstraints YouTubeShorts { get; } = new(
        AllowedContainers: new[] { "mp4", "mov", "webm", "3gp" },
        MaxDuration: TimeSpan.FromSeconds(180),
        MaxFileSizeBytes: 2_000_000_000,
        MinShortSide: 240,
        PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
        RequireVertical: true);
}

public sealed class PlatformCapabilitiesTests
{
    [Fact]
    public void Constructor_YouTubeShapedValues_StoresLimitsAndConstraints()
    {
        var capabilities = new PlatformCapabilities(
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

        capabilities.Platform.ShouldBe(Platform.YouTube);
        capabilities.TitleMaxLength.ShouldBe(100);
        capabilities.DescriptionMaxLength.ShouldBe(5000);
        capabilities.VideoConstraints.MaxDuration.ShouldBe(TimeSpan.FromSeconds(180));
        capabilities.SupportsDrafts.ShouldBeFalse();
    }

    [Fact]
    public void Constructor_AllCapabilitiesFalse_IsValid()
    {
        var capabilities = new PlatformCapabilities(
            Platform.Instagram,
            SupportsMusicSelection: false,
            SupportsAudioMixing: false,
            SupportsTitle: false,
            SupportsDescription: false,
            SupportsDrafts: false,
            SupportsManualReview: false,
            TitleMaxLength: 0,
            DescriptionMaxLength: 0,
            VideoConstraints: VideoConstraintsTests.YouTubeShorts);

        capabilities.SupportsMusicSelection.ShouldBeFalse();
        capabilities.SupportsAudioMixing.ShouldBeFalse();
    }
}

public sealed class PlatformTests
{
    [Fact]
    public void Values_ReservesInstagramAndTikTok()
    {
        Enum.IsDefined(Platform.YouTube).ShouldBeTrue();
        Enum.IsDefined(Platform.Instagram).ShouldBeTrue();
        Enum.IsDefined(Platform.TikTok).ShouldBeTrue();
    }
}
