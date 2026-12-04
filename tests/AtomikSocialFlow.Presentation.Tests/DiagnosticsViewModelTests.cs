using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class DiagnosticsViewModelTests
{
    private sealed class StubFixtureRecorder : IFixtureRecorder
    {
        public string? LastSerial { get; private set; }

        public string? LastScreenName { get; private set; }

        public Task<Result<string>> RecordAsync(string serial, string screenName, CancellationToken cancellationToken)
        {
            LastSerial = serial;
            LastScreenName = screenName;
            return Task.FromResult(Result<string>.Success("C:\\fixtures\\" + screenName));
        }
    }

    private static (DiagnosticsViewModel Vm, FakeAdbClient Adb, StubFixtureRecorder Recorder) Make()
    {
        var adb = new FakeAdbClient();
        var recorder = new StubFixtureRecorder();
        var vm = new DiagnosticsViewModel(adb, new FakeVideoTransferService(), recorder) { SelectedSerial = "SERIAL1" };
        return (vm, adb, recorder);
    }

    [Fact]
    public async Task TakeScreenshotCommand_CallsAdbClientForSelectedSerial()
    {
        var (vm, adb, _) = Make();

        await vm.TakeScreenshotCommand.ExecuteAsync(null);

        adb.CallLog.ShouldContain(c => c.Operation == nameof(IAdbClient.TakeScreenshotAsync));
    }

    [Fact]
    public async Task DumpHierarchyCommand_FlattensHierarchyIntoElements()
    {
        var (vm, adb, _) = Make();
        var button = new UiNode(0, "android.widget.Button", "com.google.android.youtube", "com.google.android.youtube:id/fab", "Create", "Create new", new UiBounds(0, 0, 100, 50), true, true, false, false, false, false, false, []);
        var root = new UiNode(0, "hierarchy", string.Empty, string.Empty, string.Empty, string.Empty, new UiBounds(0, 0, 0, 0), false, true, false, false, false, false, false, [button]);
        adb.EnqueueHierarchy(new UiHierarchy(root, 0, "<hierarchy/>"));

        await vm.DumpHierarchyCommand.ExecuteAsync(null);

        vm.Elements.Count.ShouldBe(1);
        vm.Elements[0].ResourceId.ShouldBe("com.google.android.youtube:id/fab");
        vm.Elements[0].Text.ShouldBe("Create");
        vm.Elements[0].Clickable.ShouldBeTrue();
        vm.RawHierarchyXml.ShouldBe("<hierarchy/>");
    }

    [Fact]
    public async Task ShowCurrentActivityCommand_CallsAdbClientAndExposesResult()
    {
        var (vm, adb, _) = Make();
        adb.CurrentActivity = "com.google.android.youtube/.app.honeycomb.Shell$HomeActivity";

        await vm.ShowCurrentActivityCommand.ExecuteAsync(null);

        vm.CurrentActivity.ShouldBe("com.google.android.youtube/.app.honeycomb.Shell$HomeActivity");
    }

    [Fact]
    public async Task TestTapCommand_SendsTapAtConfiguredCoordinatesForSelectedSerial()
    {
        var (vm, adb, _) = Make();
        vm.TapX = 100;
        vm.TapY = 200;

        await vm.TestTapCommand.ExecuteAsync(null);

        adb.Taps.ShouldContain(new UiPoint(100, 200));
    }

    [Fact]
    public async Task TestSwipeCommand_SendsSwipeBetweenConfiguredCoordinates()
    {
        var (vm, adb, _) = Make();
        vm.SwipeFromX = 0;
        vm.SwipeFromY = 0;
        vm.SwipeToX = 100;
        vm.SwipeToY = 100;

        await vm.TestSwipeCommand.ExecuteAsync(null);

        adb.Swipes.ShouldContain((new UiPoint(0, 0), new UiPoint(100, 100)));
    }

    [Fact]
    public async Task TestTextCommand_SendsConfiguredText()
    {
        var (vm, adb, _) = Make();
        vm.TextToType = "hello";

        await vm.TestTextCommand.ExecuteAsync(null);

        adb.TypedText.ShouldContain("hello");
    }

    [Fact]
    public async Task LaunchYouTubeCommand_LaunchesYouTubePackage()
    {
        var (vm, adb, _) = Make();

        await vm.LaunchYouTubeCommand.ExecuteAsync(null);

        adb.LaunchedIntents.ShouldContain(i => i.StringExtras != null && i.StringExtras.ContainsKey(AndroidIntent.PackageExtraKey)
            && i.StringExtras[AndroidIntent.PackageExtraKey] == "com.google.android.youtube");
    }

    [Fact]
    public async Task RecordFixtureCommand_UsesSelectedSerialAndScreenName()
    {
        var (vm, _, recorder) = Make();
        vm.FixtureScreenName = "Home";

        await vm.RecordFixtureCommand.ExecuteAsync(null);

        recorder.LastSerial.ShouldBe("SERIAL1");
        recorder.LastScreenName.ShouldBe("Home");
        vm.LastFixturePath.ShouldBe("C:\\fixtures\\Home");
    }
}
