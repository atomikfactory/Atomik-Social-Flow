using AtomikSocialFlow.Infrastructure.VideoProbing;

namespace AtomikSocialFlow.Infrastructure.Tests.VideoProbing;

public sealed class FfprobeVideoProbeTests
{
    private static string SampleAssetPath => Path.Combine(AppContext.BaseDirectory, "Assets", "sample-vertical.mp4");

    private const string SampleFfprobeJson =
        """
        {
            "streams": [
                {
                    "index": 0,
                    "codec_name": "h264",
                    "codec_type": "video",
                    "width": 144,
                    "height": 256,
                    "duration": "1.000000"
                }
            ],
            "format": {
                "filename": "sample-vertical.mp4",
                "format_name": "mov,mp4,m4a,3gp,3g2,mj2",
                "duration": "1.000000",
                "size": "20090"
            }
        }
        """;

    private const string AudioOnlyFfprobeJson =
        """
        {
            "streams": [
                { "index": 0, "codec_type": "audio" }
            ],
            "format": { "duration": "2.000000", "size": "4096" }
        }
        """;

    [Fact]
    public void ParseJson_SampleFixture_ReturnsExpectedVideoAsset()
    {
        var result = FfprobeVideoProbe.ParseJson(SampleFfprobeJson, @"C:\videos\sample-vertical.mp4");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Width.ShouldBe(144);
        result.Value.Height.ShouldBe(256);
        result.Value.Duration.ShouldBe(TimeSpan.FromSeconds(1));
        result.Value.SizeBytes.ShouldBe(20090);
        result.Value.Container.ShouldBe("mp4");
    }

    [Fact]
    public void ParseJson_NoVideoStream_ReturnsNoVideoStreamError()
    {
        var result = FfprobeVideoProbe.ParseJson(AudioOnlyFfprobeJson, @"C:\videos\audio-only.mp4");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(VideoProbeErrorCodes.NoVideoStream);
    }

    [Fact]
    public void ParseJson_InvalidJson_ReturnsProbeFailedError()
    {
        var result = FfprobeVideoProbe.ParseJson("{ not json", @"C:\videos\broken.mp4");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(VideoProbeErrorCodes.ProbeFailed);
    }

    [Fact]
    public async Task ProbeAsync_RealFfprobeOnSampleClip_ReturnsExpectedDimensions()
    {
        var probe = new FfprobeVideoProbe();

        var result = await probe.ProbeAsync(SampleAssetPath, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Width.ShouldBe(144);
        result.Value.Height.ShouldBe(256);
        result.Value.Container.ShouldBe("mp4");
    }

    [Fact]
    public async Task ProbeAsync_MissingFile_ReturnsFileNotFound()
    {
        var probe = new FfprobeVideoProbe();

        var result = await probe.ProbeAsync(
            Path.Combine(AppContext.BaseDirectory, "Assets", "does-not-exist.mp4"), TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(VideoProbeErrorCodes.FileNotFound);
    }

    [Fact]
    public void FfprobePath_NoOverride_ResolvesToAnExistingExecutableOrWellKnownFallback()
    {
        var probe = new FfprobeVideoProbe();

        // Either resolved from PATH (exists) or the documented ffmpeg install fallback.
        (File.Exists(probe.FfprobePath) || probe.FfprobePath == "ffprobe").ShouldBeTrue();
    }
}
