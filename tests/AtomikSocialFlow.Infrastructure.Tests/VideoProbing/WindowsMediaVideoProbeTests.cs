using AtomikSocialFlow.Infrastructure.VideoProbing;

namespace AtomikSocialFlow.Infrastructure.Tests.VideoProbing;

[Trait("Category", "Windows")]
public sealed class WindowsMediaVideoProbeTests
{
    private static string SampleAssetPath => Path.Combine(AppContext.BaseDirectory, "Assets", "sample-vertical.mp4");

    [Fact]
    public async Task ProbeAsync_SampleVerticalClip_ReturnsExpectedDimensionsAndOrientation()
    {
        var probe = new WindowsMediaVideoProbe();

        var result = await probe.ProbeAsync(SampleAssetPath, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Width.ShouldBe(144);
        result.Value.Height.ShouldBe(256);
        result.Value.Orientation.ShouldBe(Domain.VideoOrientation.Portrait);
        result.Value.Container.ShouldBe("mp4");
        result.Value.Duration.ShouldBeInRange(TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(1500));
        result.Value.SizeBytes.ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task ProbeAsync_MissingFile_ReturnsFileNotFound()
    {
        var probe = new WindowsMediaVideoProbe();

        var result = await probe.ProbeAsync(
            Path.Combine(AppContext.BaseDirectory, "Assets", "does-not-exist.mp4"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(VideoProbeErrorCodes.FileNotFound);
    }

    [Theory]
    [InlineData(@"C:\videos\clip.MP4", "mp4")]
    [InlineData(@"C:\videos\clip.MOV", "mov")]
    [InlineData(@"C:\videos\clip.webm", "webm")]
    public void ContainerFromExtension_MixedCaseExtension_ReturnsLowercaseNoDot(string path, string expected)
    {
        WindowsMediaVideoProbe.ContainerFromExtension(path).ShouldBe(expected);
    }

    // Regression for a real "Video.ProbeFailed" field failure: StorageFile.GetFileFromPathAsync
    // requires a normalized Windows path and throws "The specified path is invalid" on one built
    // with forward slashes (e.g. C:/Users/.../clip.mp4), even though File.Exists and every other
    // .NET file API tolerate '/' as a directory separator on Windows.
    [Fact]
    public async Task ProbeAsync_ForwardSlashPath_IsNormalizedBeforeWinRTCall()
    {
        var probe = new WindowsMediaVideoProbe();
        var forwardSlashPath = SampleAssetPath.Replace('\\', '/');

        var result = await probe.ProbeAsync(forwardSlashPath, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Width.ShouldBe(144);
        result.Value.Height.ShouldBe(256);
    }
}
