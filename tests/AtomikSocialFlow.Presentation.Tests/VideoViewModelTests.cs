using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class VideoViewModelTests
{
    private static readonly VideoConstraints _youTubeConstraints = new(
        AllowedContainers: ["mp4", "mov", "webm", "3gp"],
        MaxDuration: TimeSpan.FromSeconds(180),
        MaxFileSizeBytes: 2_000_000_000,
        MinShortSide: 240,
        PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
        RequireVertical: true);

    private static readonly PlatformCapabilities _youTubeCapabilities = new(
        Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: false,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: _youTubeConstraints);

    // A stricter platform (shorter max duration) so re-validation-on-platform-change has something to catch.
    private static readonly PlatformCapabilities _strictCapabilities = new(
        Platform.Instagram,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: false,
        SupportsDrafts: true,
        SupportsManualReview: true,
        TitleMaxLength: 2200,
        DescriptionMaxLength: 0,
        VideoConstraints: new VideoConstraints(["mp4"], TimeSpan.FromSeconds(15), 4_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true));

    private sealed class FakeRegistry(params PlatformCapabilities[] capabilities) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            new Error("Platform.NotRegistered", "not registered");

        public IReadOnlyList<PlatformCapabilities> All() => capabilities;
    }

    private sealed class StubFilePicker : IFilePicker
    {
        public string? PathToReturn { get; set; }

        public Task<string?> PickVideoFileAsync(CancellationToken cancellationToken) => Task.FromResult(PathToReturn);
    }

    private static (VideoViewModel Vm, FakeFileSystem FileSystem, FakeVideoProbe Probe, StubFilePicker Picker, PlatformSelectionViewModel PlatformSelection) Make(
        params PlatformCapabilities[] capabilities)
    {
        var fileSystem = new FakeFileSystem();
        var probe = new FakeVideoProbe();
        var picker = new StubFilePicker();
        var useCase = new SelectVideoUseCase(fileSystem, probe);
        var platformSelection = new PlatformSelectionViewModel(
            new FakeRegistry(capabilities.Length == 0 ? [_youTubeCapabilities] : capabilities), new FakeSettingsStore());
        var vm = new VideoViewModel(useCase, picker, platformSelection);
        return (vm, fileSystem, probe, picker, platformSelection);
    }

    [Fact]
    public async Task AcceptDroppedPathsAsync_SingleValidMp4_ShowsSummaryAndIsValid()
    {
        var (vm, fileSystem, probe, _, _) = Make();
        fileSystem.AddFile("C:\\clip.mp4", 5_000_000);
        probe.AddAsset("C:\\clip.mp4", new VideoAsset("C:\\clip.mp4", "clip.mp4", 5_000_000, TimeSpan.FromSeconds(42), 1080, 1920, "mp4"));

        await vm.AcceptDroppedPathsAsync(["C:\\clip.mp4"], TestContext.Current.CancellationToken);

        vm.IsValid.ShouldBeTrue();
        vm.Errors.ShouldBeEmpty();
        vm.FileName.ShouldBe("clip.mp4");
        vm.DurationText.ShouldBe("00:42");
        vm.ResolutionText.ShouldBe("1080x1920");
        vm.OrientationText.ShouldBe(nameof(VideoOrientation.Portrait));
        vm.SizeText.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task AcceptDroppedPathsAsync_MultipleFiles_ShowsOneVideoAtATimeAndSelectsNone()
    {
        var (vm, _, _, _, _) = Make();

        await vm.AcceptDroppedPathsAsync(["C:\\a.mp4", "C:\\b.mp4"], TestContext.Current.CancellationToken);

        vm.Errors.ShouldContain("One video at a time");
        vm.Asset.ShouldBeNull();
        vm.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task AcceptDroppedPathsAsync_NonVideoExtension_ShowsUnsupportedFormatError()
    {
        var (vm, _, _, _, _) = Make();

        await vm.AcceptDroppedPathsAsync(["C:\\notes.txt"], TestContext.Current.CancellationToken);

        vm.Errors.ShouldContain(e => e.Contains("Unsupported", StringComparison.Ordinal));
        vm.Asset.ShouldBeNull();
        vm.IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task AcceptDroppedPathsAsync_TooLongVideo_IsRejectedWithMessage()
    {
        var (vm, fileSystem, probe, _, _) = Make();
        fileSystem.AddFile("C:\\long.mp4", 5_000_000);
        probe.AddAsset("C:\\long.mp4", new VideoAsset("C:\\long.mp4", "long.mp4", 5_000_000, TimeSpan.FromSeconds(200), 1080, 1920, "mp4"));

        await vm.AcceptDroppedPathsAsync(["C:\\long.mp4"], TestContext.Current.CancellationToken);

        vm.IsValid.ShouldBeFalse();
        vm.Errors.ShouldContain(e => e.Contains("Duration", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AcceptDroppedPathsAsync_LandscapeVideo_ShowsWarningButValid()
    {
        var (vm, fileSystem, probe, _, _) = Make();
        fileSystem.AddFile("C:\\land.mp4", 5_000_000);
        probe.AddAsset("C:\\land.mp4", new VideoAsset("C:\\land.mp4", "land.mp4", 5_000_000, TimeSpan.FromSeconds(10), 1920, 1080, "mp4"));

        await vm.AcceptDroppedPathsAsync(["C:\\land.mp4"], TestContext.Current.CancellationToken);

        vm.IsValid.ShouldBeTrue();
        vm.Warnings.ShouldContain(w => w.Contains("vertical", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task PickFileCommand_UsesFilePickerAndValidates()
    {
        var (vm, fileSystem, probe, picker, _) = Make();
        picker.PathToReturn = "C:\\picked.mp4";
        fileSystem.AddFile("C:\\picked.mp4", 1_000);
        probe.AddAsset("C:\\picked.mp4", new VideoAsset("C:\\picked.mp4", "picked.mp4", 1_000, TimeSpan.FromSeconds(5), 1080, 1920, "mp4"));

        await vm.PickFileCommand.ExecuteAsync(null);

        vm.IsValid.ShouldBeTrue();
        vm.FileName.ShouldBe("picked.mp4");
    }

    [Fact]
    public async Task AcceptDroppedPathsAsync_SecondValidDrop_ClearsPreviousErrors()
    {
        var (vm, fileSystem, probe, _, _) = Make();
        await vm.AcceptDroppedPathsAsync(["C:\\notes.txt"], TestContext.Current.CancellationToken);
        vm.Errors.ShouldNotBeEmpty();

        fileSystem.AddFile("C:\\clip.mp4", 1_000);
        probe.AddAsset("C:\\clip.mp4", new VideoAsset("C:\\clip.mp4", "clip.mp4", 1_000, TimeSpan.FromSeconds(5), 1080, 1920, "mp4"));
        await vm.AcceptDroppedPathsAsync(["C:\\clip.mp4"], TestContext.Current.CancellationToken);

        vm.Errors.ShouldBeEmpty();
        vm.IsValid.ShouldBeTrue();
    }

    [Fact]
    public async Task SwitchingPlatform_RevalidatesTheCurrentFileAgainstTheNewConstraints()
    {
        var (vm, fileSystem, probe, _, platformSelection) = Make(_youTubeCapabilities, _strictCapabilities);
        fileSystem.AddFile("C:\\clip.mp4", 1_000);
        probe.AddAsset("C:\\clip.mp4", new VideoAsset("C:\\clip.mp4", "clip.mp4", 1_000, TimeSpan.FromSeconds(42), 1080, 1920, "mp4"));
        await vm.AcceptDroppedPathsAsync(["C:\\clip.mp4"], TestContext.Current.CancellationToken);
        vm.IsValid.ShouldBeTrue("42 s is within YouTube's 180 s limit");

        platformSelection.SelectPlatform(Platform.Instagram);

        vm.IsValid.ShouldBeFalse("42 s exceeds the stricter platform's 15 s limit");
        vm.Errors.ShouldContain(e => e.Contains("Duration", StringComparison.Ordinal));
        vm.FileName.ShouldBe("clip.mp4", "the asset itself is kept; only validation re-runs");
    }

    [Fact]
    public async Task SwitchingPlatform_WithNoFileSelectedYet_DoesNothing()
    {
        var (vm, _, _, _, platformSelection) = Make(_youTubeCapabilities, _strictCapabilities);

        platformSelection.SelectPlatform(Platform.Instagram);

        vm.Asset.ShouldBeNull();
        vm.Errors.ShouldBeEmpty();
    }

    // ---- Multi-select union validation (docs/plan/09 §5.1: "must pass every selected platform") ----

    [Fact]
    public async Task MultiplePlatformsSelected_FileValidForAllOfThem_IsValidWithNoErrors()
    {
        var (vm, fileSystem, probe, _, platformSelection) = Make(_youTubeCapabilities, _strictCapabilities);
        platformSelection.SelectAllPlatforms();
        fileSystem.AddFile("C:\\clip.mp4", 1_000);
        probe.AddAsset("C:\\clip.mp4", new VideoAsset("C:\\clip.mp4", "clip.mp4", 1_000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4"));

        await vm.AcceptDroppedPathsAsync(["C:\\clip.mp4"], TestContext.Current.CancellationToken);

        vm.IsValid.ShouldBeTrue();
        vm.Errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task MultiplePlatformsSelected_FileFailsOneOfThem_IsInvalidWithOnlyThatPlatformsPrefixedError()
    {
        var (vm, fileSystem, probe, _, platformSelection) = Make(_youTubeCapabilities, _strictCapabilities);
        platformSelection.SelectAllPlatforms();
        fileSystem.AddFile("C:\\clip.mp4", 1_000);
        // 42 s: within YouTube's 180 s limit, but over the strict (Instagram-shaped) platform's 15 s limit.
        probe.AddAsset("C:\\clip.mp4", new VideoAsset("C:\\clip.mp4", "clip.mp4", 1_000, TimeSpan.FromSeconds(42), 1080, 1920, "mp4"));

        await vm.AcceptDroppedPathsAsync(["C:\\clip.mp4"], TestContext.Current.CancellationToken);

        vm.IsValid.ShouldBeFalse();
        vm.Errors.Count.ShouldBe(1);
        vm.Errors.ShouldContain(e => e.StartsWith("Instagram:", StringComparison.Ordinal) && e.Contains("Duration", StringComparison.Ordinal));
        vm.Errors.ShouldNotContain(e => e.StartsWith("YouTube:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task MultiplePlatformsSelected_FileFailsBoth_ProducesOnePrefixedErrorPerPlatform()
    {
        var (vm, fileSystem, probe, _, platformSelection) = Make(_youTubeCapabilities, _strictCapabilities);
        platformSelection.SelectAllPlatforms();
        fileSystem.AddFile("C:\\long.mp4", 5_000_000);
        // 200 s exceeds both YouTube's 180 s and the strict platform's 15 s limits.
        probe.AddAsset("C:\\long.mp4", new VideoAsset("C:\\long.mp4", "long.mp4", 5_000_000, TimeSpan.FromSeconds(200), 1080, 1920, "mp4"));

        await vm.AcceptDroppedPathsAsync(["C:\\long.mp4"], TestContext.Current.CancellationToken);

        vm.IsValid.ShouldBeFalse();
        vm.Errors.Count(e => e.Contains("Duration", StringComparison.Ordinal)).ShouldBe(2);
        vm.Errors.ShouldContain(e => e.StartsWith("YouTube:", StringComparison.Ordinal));
        vm.Errors.ShouldContain(e => e.StartsWith("Instagram:", StringComparison.Ordinal));
    }
}
