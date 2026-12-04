using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

/// <summary>Behaviour added by the UI redesign (docs/plan/08-ui-redesign.md §5): catalog search,
/// edit, import/export; adb status in Settings and the Device panel; mix reset; video HasAsset.</summary>
public sealed class RedesignViewModelTests
{
    private sealed class StubLocator(Result<string> result) : IAdbLocator
    {
        public Result<string> Locate() => result;
    }

    private sealed class RecordingShellLauncher : IShellLauncher
    {
        public List<string> OpenedFolders { get; } = [];

        public List<string> OpenedUrls { get; } = [];

        public void OpenFolder(string path) => OpenedFolders.Add(path);

        public void OpenUrl(string url) => OpenedUrls.Add(url);
    }

    [Fact]
    public async Task Music_SearchText_FiltersOnArtistTitleAndAlias_CaseInsensitively()
    {
        var catalog = new FakeMusicCatalog();
        catalog.Seed(new MusicTrack("1", "Atomik Circus", "Crowd Noise", aliases: ["crowd"]));
        catalog.Seed(new MusicTrack("2", "Daft Punk", "Around the World"));
        var vm = new MusicViewModel(catalog);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        vm.FilteredTracks.Count.ShouldBe(2);

        vm.SearchText = "daft";
        vm.FilteredTracks.Select(t => t.TrackId).ShouldBe(["2"]);

        vm.SearchText = "CROWD";
        vm.FilteredTracks.Select(t => t.TrackId).ShouldBe(["1"]);

        vm.SearchText = "";
        vm.FilteredTracks.Count.ShouldBe(2);
        vm.CountText.ShouldBe("2 tracks");
        vm.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public async Task Music_Edit_SavesNewArtistAndTitle_KeepsIdAndSelection()
    {
        var catalog = new FakeMusicCatalog();
        catalog.Seed(new MusicTrack("1", "Atomik Circus", "Crowd Noize", aliases: ["crowd"]));
        var vm = new MusicViewModel(catalog);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        vm.SelectedTrack = vm.Tracks[0];

        vm.BeginEditCommand.Execute(vm.Tracks[0]);
        vm.IsEditing.ShouldBeTrue();
        vm.EditTitle = "Crowd Noise";
        await vm.SaveEditCommand.ExecuteAsync(null);

        vm.IsEditing.ShouldBeFalse();
        vm.Tracks.ShouldHaveSingleItem();
        vm.Tracks[0].TrackId.ShouldBe("1");
        vm.Tracks[0].Title.ShouldBe("Crowd Noise");
        vm.Tracks[0].Aliases.ShouldBe(["crowd"]);
        vm.SelectedTrack!.Title.ShouldBe("Crowd Noise");
        (await catalog.GetAsync("1", TestContext.Current.CancellationToken)).Value.Title.ShouldBe("Crowd Noise");
    }

    [Fact]
    public async Task Music_Edit_BlankTitle_IsRejectedWithError()
    {
        var catalog = new FakeMusicCatalog();
        catalog.Seed(new MusicTrack("1", "Atomik Circus", "Crowd Noise"));
        var vm = new MusicViewModel(catalog);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);

        vm.BeginEditCommand.Execute(vm.Tracks[0]);
        vm.EditTitle = "   ";
        await vm.SaveEditCommand.ExecuteAsync(null);

        vm.Error.ShouldBe("Artist and title are required.");
        vm.IsEditing.ShouldBeTrue();
        vm.Tracks[0].Title.ShouldBe("Crowd Noise");
    }

    [Fact]
    public async Task Music_ExportThenImport_RoundTrips_AndSkipsDuplicates()
    {
        var source = new FakeMusicCatalog();
        source.Seed(new MusicTrack("1", "Atomik Circus", "Crowd Noise", aliases: ["crowd"], album: "Live"));
        source.Seed(new MusicTrack("2", "Daft Punk", "Around the World"));
        var exporter = new MusicViewModel(source);
        await exporter.RefreshAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(Path.GetTempPath(), $"asf-catalog-{Guid.NewGuid():N}.json");
        try
        {
            (await exporter.ExportToFileAsync(path, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

            var target = new FakeMusicCatalog();
            target.Seed(new MusicTrack("x", "daft punk", "around the world")); // same track, different case
            var importer = new MusicViewModel(target);
            await importer.RefreshAsync(TestContext.Current.CancellationToken);

            var result = await importer.ImportFromFileAsync(path, TestContext.Current.CancellationToken);

            result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
            result.Value.Added.ShouldBe(1);
            result.Value.Skipped.ShouldBe(1);
            importer.Tracks.Count.ShouldBe(2);
            var imported = importer.Tracks.Single(t => t.Artist == "Atomik Circus");
            imported.Aliases.ShouldBe(["crowd"]);
            imported.Album.ShouldBe("Live");
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Music_Import_UnreadableFile_ReportsErrorAndChangesNothing()
    {
        var catalog = new FakeMusicCatalog();
        var vm = new MusicViewModel(catalog);
        await vm.RefreshAsync(TestContext.Current.CancellationToken);
        var path = Path.Combine(Path.GetTempPath(), $"asf-bad-{Guid.NewGuid():N}.json");
        await File.WriteAllTextAsync(path, "{ not json", TestContext.Current.CancellationToken);
        try
        {
            var result = await vm.ImportFromFileAsync(path, TestContext.Current.CancellationToken);

            result.IsFailure.ShouldBeTrue();
            result.Error.Code.ShouldBe("Catalog.ImportFailed");
            vm.Tracks.ShouldBeEmpty();
            vm.IsEmpty.ShouldBeTrue();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Settings_AdbFound_ExposesResolvedPath_AndOpensItsFolder()
    {
        var shell = new RecordingShellLauncher();
        var vm = new SettingsViewModel(new FakeSettingsStore(), new StubLocator(@"C:\sdk\platform-tools\adb.exe"), shellLauncher: shell);

        vm.IsAdbFound.ShouldBeTrue();
        vm.ResolvedAdbPath.ShouldBe(@"C:\sdk\platform-tools\adb.exe");
        vm.AdbProblem.ShouldBeNull();

        vm.OpenAdbFolderCommand.Execute(null);
        shell.OpenedFolders.ShouldBe([@"C:\sdk\platform-tools"]);
    }

    [Fact]
    public void Settings_AdbMissing_ExposesTheLocatorsExplanation()
    {
        var vm = new SettingsViewModel(new FakeSettingsStore(), new StubLocator(new Error("Adb.NotFound", "adb.exe could not be located.")));

        vm.IsAdbFound.ShouldBeFalse();
        vm.ResolvedAdbPath.ShouldBeNull();
        vm.AdbProblem.ShouldBe("adb.exe could not be located.");
    }

    [Fact]
    public async Task Settings_Save_TrimsOverride_AndStoresNullForBlank()
    {
        var store = new FakeSettingsStore();
        var vm = new SettingsViewModel(store) { AdbPathOverride = "   " };

        await vm.SaveCommand.ExecuteAsync(null);

        (await store.LoadAsync(TestContext.Current.CancellationToken)).Value.AdbPathOverride.ShouldBeNull();
        vm.StatusMessage.ShouldNotBeNull();
    }

    [Fact]
    public void Settings_OpenDataFolder_UsesTheFolderTheAppProvided()
    {
        var shell = new RecordingShellLauncher();
        var vm = new SettingsViewModel(new FakeSettingsStore(), shellLauncher: shell) { DataFolderPath = @"C:\data\asf" };

        vm.OpenDataFolderCommand.Execute(null);

        shell.OpenedFolders.ShouldBe([@"C:\data\asf"]);
    }

    [Fact]
    public async Task Device_AdbMissing_SaysSoInsteadOfNoDeviceConnected()
    {
        var deviceService = new FakeDeviceService();
        var vm = new DeviceViewModel(deviceService, new FakeSettingsStore(), new ImmediateDispatcher(),
            new StubLocator(new Error("Adb.NotFound", "adb.exe could not be located.")));

        deviceService.PublishDevices([]);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.IsAdbMissing.ShouldBeTrue();
        vm.AdbProblem.ShouldBe("adb.exe could not be located.");
        vm.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task Device_AdbFound_DoesNotFlagAProblem()
    {
        var deviceService = new FakeDeviceService();
        var vm = new DeviceViewModel(deviceService, new FakeSettingsStore(), new ImmediateDispatcher(), new StubLocator(@"C:\adb.exe"));

        deviceService.PublishDevices(FakeDevice.Pixel());
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.IsAdbMissing.ShouldBeFalse();
        vm.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public void AudioMix_ResetToDefault_RestoresHundredThirty()
    {
        var store = new FakeSettingsStore();
        var vm = new AudioMixViewModel(new Application.ConfigureAudioUseCase(store), store) { OriginalVolume = 40, AddedMusicVolume = 90 };
        vm.IsDefault.ShouldBeFalse();

        vm.ResetToDefaultCommand.Execute(null);

        vm.OriginalVolume.ShouldBe(100);
        vm.AddedMusicVolume.ShouldBe(30);
        vm.IsDefault.ShouldBeTrue();
    }
}
