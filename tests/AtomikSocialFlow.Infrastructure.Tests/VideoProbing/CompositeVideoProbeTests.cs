using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.VideoProbing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.VideoProbing;

public sealed class CompositeVideoProbeTests
{
    private sealed class StubVideoProbe(Func<string, Result<VideoAsset>> respond) : IVideoProbe
    {
        public int CallCount { get; private set; }

        public Task<Result<VideoAsset>> ProbeAsync(string filePath, CancellationToken cancellationToken)
        {
            CallCount++;
            return Task.FromResult(respond(filePath));
        }
    }

    private static VideoAsset CreateAsset() =>
        new(@"C:\videos\clip.mp4", "clip.mp4", 1024, TimeSpan.FromSeconds(5), 1080, 1920, "mp4");

    [Fact]
    public async Task ProbeAsync_PrimarySucceeds_ReturnsPrimaryResultWithoutCallingFallback()
    {
        var asset = CreateAsset();
        var primary = new StubVideoProbe(_ => Result<VideoAsset>.Success(asset));
        var fallback = new StubVideoProbe(_ => Result<VideoAsset>.Success(asset));
        var composite = new CompositeVideoProbe(primary, fallback, NullLogger<CompositeVideoProbe>.Instance);

        var result = await composite.ProbeAsync(@"C:\videos\clip.mp4", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        fallback.CallCount.ShouldBe(0);
    }

    [Fact]
    public async Task ProbeAsync_PrimaryFailsWithProbeFailed_FallsBackToSecondProbe()
    {
        var asset = CreateAsset();
        var primary = new StubVideoProbe(_ => new Error(VideoProbeErrorCodes.ProbeFailed, "boom"));
        var fallback = new StubVideoProbe(_ => Result<VideoAsset>.Success(asset));
        var composite = new CompositeVideoProbe(primary, fallback, NullLogger<CompositeVideoProbe>.Instance);

        var result = await composite.ProbeAsync(@"C:\videos\clip.mp4", TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        fallback.CallCount.ShouldBe(1);
    }

    [Fact]
    public async Task ProbeAsync_PrimaryFailsWithFileNotFound_DoesNotFallBack()
    {
        var primary = new StubVideoProbe(_ => new Error(VideoProbeErrorCodes.FileNotFound, "missing"));
        var fallback = new StubVideoProbe(_ => Result<VideoAsset>.Success(CreateAsset()));
        var composite = new CompositeVideoProbe(primary, fallback, NullLogger<CompositeVideoProbe>.Instance);

        var result = await composite.ProbeAsync(@"C:\videos\missing.mp4", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(VideoProbeErrorCodes.FileNotFound);
        fallback.CallCount.ShouldBe(0);
    }

    [Fact]
    public async Task ProbeAsync_BothFail_ReturnsFallbackError()
    {
        var primary = new StubVideoProbe(_ => new Error(VideoProbeErrorCodes.ProbeFailed, "primary boom"));
        var fallback = new StubVideoProbe(_ => new Error(VideoProbeErrorCodes.ProbeFailed, "fallback boom"));
        var composite = new CompositeVideoProbe(primary, fallback, NullLogger<CompositeVideoProbe>.Instance);

        var result = await composite.ProbeAsync(@"C:\videos\clip.mp4", TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Message.ShouldBe("fallback boom");
    }
}
