using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Diagnostics;
using AtomikSocialFlow.Infrastructure.Tests.TestSupport;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.Diagnostics;

public sealed class FixtureRecorderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));
    private readonly StubAdbClient _adbClient = new();

    private FixtureRecorder CreateRecorder() => new(_adbClient, NullLogger<FixtureRecorder>.Instance);

    private static UiHierarchy CreateHierarchy(string rawXml) =>
        new(new UiNode(0, "root", "pkg", "id/root", string.Empty, string.Empty, default, false, true, false, false, false, false, false, []), 0, rawXml);

    [Theory]
    [InlineData("  versionName=21.37.42\n", "21.37.42")]
    [InlineData("versionName=1.0", "1.0")]
    [InlineData("no version here", null)]
    [InlineData("", null)]
    public void ParseVersionName_VariousInputs_ExtractsOrFails(string dumpsysOutput, string? expectedVersion)
    {
        var result = FixtureRecorder.ParseVersionName(dumpsysOutput);

        if (expectedVersion is null)
        {
            result.IsFailure.ShouldBeTrue();
        }
        else
        {
            result.IsSuccess.ShouldBeTrue();
            result.Value.ShouldBe(expectedVersion);
        }
    }

    [Fact]
    public async Task RecordAsync_AllCapturesSucceed_WritesFilesUnderVersionAndScreenFolder()
    {
        _adbClient.ShellResult = new ShellResult(0, "versionName=21.37.42", string.Empty, TimeSpan.Zero);
        _adbClient.HierarchyResult = CreateHierarchy("<hierarchy/>");
        _adbClient.ScreenshotResult = new Screenshot(new byte[] { 1, 2, 3 }, 1080, 1920);
        _adbClient.ActivityResult = "com.google.android.youtube/.HomeActivity";
        var recorder = CreateRecorder();

        var result = await recorder.RecordAsync("SERIAL1", "Home", _root, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(Path.Combine(_root, "21.37.42", "Home"));
        File.Exists(Path.Combine(result.Value, "hierarchy.xml")).ShouldBeTrue();
        File.Exists(Path.Combine(result.Value, "screenshot.png")).ShouldBeTrue();
        File.Exists(Path.Combine(result.Value, "activity.txt")).ShouldBeTrue();
        (await File.ReadAllTextAsync(Path.Combine(result.Value, "activity.txt"), TestContext.Current.CancellationToken))
            .ShouldBe("com.google.android.youtube/.HomeActivity");
    }

    [Fact]
    public async Task RecordAsync_VersionNotFound_ReturnsFailureWithoutWritingAnyFiles()
    {
        _adbClient.ShellResult = new ShellResult(0, "no version info", string.Empty, TimeSpan.Zero);
        var recorder = CreateRecorder();

        var result = await recorder.RecordAsync("SERIAL1", "Home", _root, TestContext.Current.CancellationToken);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("FixtureRecorder.VersionNotFound");
        Directory.Exists(_root).ShouldBeFalse();
    }

    [Fact]
    public async Task RecordAsync_ShellCommandTargetsYouTubePackage()
    {
        _adbClient.ShellResult = new ShellResult(0, "versionName=1.2.3", string.Empty, TimeSpan.Zero);
        _adbClient.HierarchyResult = CreateHierarchy("<hierarchy/>");
        _adbClient.ScreenshotResult = new Screenshot(new byte[] { 1 }, 1, 1);
        _adbClient.ActivityResult = "x";
        var recorder = CreateRecorder();

        await recorder.RecordAsync("SERIAL1", "Home", _root, TestContext.Current.CancellationToken);

        var call = _adbClient.ShellCalls.ShouldHaveSingleItem();
        call.Command.Arguments.ShouldBe(["dumpsys", "package", "com.google.android.youtube"]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
