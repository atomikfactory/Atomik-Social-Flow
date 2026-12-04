using AtomikSocialFlow.Infrastructure.Adb.Parsing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class PushProgressParserTests
{
    [Theory]
    [InlineData("[ 45%] /sdcard/Movies/AtomikSocialFlow/clip.mp4", 45)]
    [InlineData("[100%] /sdcard/Movies/AtomikSocialFlow/clip.mp4", 100)]
    [InlineData("[  0%] /sdcard/Movies/AtomikSocialFlow/clip.mp4", 0)]
    public void TryParseProgressPercent_ProgressLine_ReturnsPercent(string line, int expected)
    {
        PushProgressParser.TryParseProgressPercent(line).ShouldBe(expected);
    }

    [Fact]
    public void TryParseProgressPercent_NonProgressLine_ReturnsNull()
    {
        PushProgressParser.TryParseProgressPercent("1 file pushed, 0 skipped.").ShouldBeNull();
    }

    [Fact]
    public void TryParseSummary_FinalSummaryLine_ExtractsBytesAndSeconds()
    {
        const string line = "1 file pushed, 0 skipped. 28.1 MB/s (5250019 bytes in 0.178s)";

        var summary = PushProgressParser.TryParseSummary(line);

        summary.ShouldNotBeNull();
        summary!.Value.BytesTransferred.ShouldBe(5250019L);
        summary.Value.Seconds.ShouldBe(0.178);
    }

    [Fact]
    public void TryParseSummary_ProgressLine_ReturnsNull()
    {
        PushProgressParser.TryParseSummary("[ 45%] /sdcard/clip.mp4").ShouldBeNull();
    }
}
