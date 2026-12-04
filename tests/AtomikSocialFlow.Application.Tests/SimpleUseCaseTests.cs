using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Application.Tests;

public sealed class ConnectDeviceUseCaseTests
{
    [Fact]
    public async Task ExecuteAsync_KnownSerial_ReturnsDeviceInfo()
    {
        var deviceService = new FakeDeviceService();
        deviceService.PublishDevices(FakeDevice.Pixel());
        var useCase = new ConnectDeviceUseCase(deviceService);

        var result = await useCase.ExecuteAsync(FakeDevice.DefaultSerial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Serial.ShouldBe(FakeDevice.DefaultSerial);
    }

    [Fact]
    public async Task ExecuteAsync_UnknownSerial_ReturnsError()
    {
        var useCase = new ConnectDeviceUseCase(new FakeDeviceService());

        var result = await useCase.ExecuteAsync("nope", CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
    }
}

public sealed class SelectVideoUseCaseTests
{
    private static readonly VideoConstraints _constraints = new(
        new[] { "mp4" }, TimeSpan.FromSeconds(180), 2_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true);

    [Fact]
    public async Task ExecuteAsync_MissingFile_ReturnsInvalidWithoutProbing()
    {
        var fileSystem = new FakeFileSystem();
        var probe = new FakeVideoProbe();
        var useCase = new SelectVideoUseCase(fileSystem, probe);

        var result = await useCase.ExecuteAsync("C:\\missing.mp4", _constraints, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Validation.IsValid.ShouldBeFalse();
        result.Value.Validation.Errors.ShouldContain(i => i.Code == "Video.NotFound");
    }

    [Fact]
    public async Task ExecuteAsync_ValidFile_ProbesAndValidates()
    {
        var fileSystem = new FakeFileSystem();
        fileSystem.AddFile("C:\\v.mp4", 1_000_000);
        var probe = new FakeVideoProbe();
        var asset = new VideoAsset("C:\\v.mp4", "v.mp4", 1_000_000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        probe.AddAsset("C:\\v.mp4", asset);
        var useCase = new SelectVideoUseCase(fileSystem, probe);

        var result = await useCase.ExecuteAsync("C:\\v.mp4", _constraints, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Validation.IsValid.ShouldBeTrue();
        result.Value.Asset.ShouldBe(asset);
    }

    [Fact]
    public async Task ExecuteAsync_UnreadableFile_ReturnsInvalidWithoutProbing()
    {
        var fileSystem = new FakeFileSystem();
        fileSystem.AddFile("C:\\v.mp4", 1_000_000, readable: false);
        var probe = new FakeVideoProbe();
        var useCase = new SelectVideoUseCase(fileSystem, probe);

        var result = await useCase.ExecuteAsync("C:\\v.mp4", _constraints, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Validation.Errors.ShouldContain(i => i.Code == "Video.NotReadable");
    }
}

public sealed class SelectMusicUseCaseTests
{
    [Fact]
    public async Task ExecuteAsync_KnownTrack_ReturnsSelection()
    {
        var catalog = new FakeMusicCatalog();
        catalog.Seed(new MusicTrack("id-1", "Atomik Circus", "My Song"));
        var useCase = new SelectMusicUseCase(catalog);

        var result = await useCase.ExecuteAsync("id-1", MusicSelectionMode.Automatic, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Query.ShouldBe("Atomik Circus My Song");
    }

    [Fact]
    public async Task ExecuteAsync_UnknownTrack_ReturnsError()
    {
        var useCase = new SelectMusicUseCase(new FakeMusicCatalog());

        var result = await useCase.ExecuteAsync("missing", MusicSelectionMode.Automatic, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
    }
}

public sealed class ConfigureAudioUseCaseTests
{
    [Fact]
    public async Task ExecuteAsync_ValidValues_PersistsAsDefaultInSettings()
    {
        var settingsStore = new FakeSettingsStore();
        var useCase = new ConfigureAudioUseCase(settingsStore);

        var result = await useCase.ExecuteAsync(new Percentage(90), new Percentage(25), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var loaded = await settingsStore.LoadAsync(CancellationToken.None);
        loaded.Value.DefaultAudioMix.OriginalVolume.Value.ShouldBe(90);
        loaded.Value.DefaultAudioMix.AddedMusicVolume.Value.ShouldBe(25);
    }
}

public sealed class SetMetadataUseCaseTests
{
    private static readonly PlatformCapabilities _capabilities = new(
        Platform.YouTube, true, true, true, true, false, true, 100, 5000,
        new VideoConstraints(new[] { "mp4" }, TimeSpan.FromSeconds(180), 2_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true));

    [Fact]
    public void Execute_ValidInputs_ReturnsMetadata()
    {
        var useCase = new SetMetadataUseCase();

        var result = useCase.Execute("Title", "Description", _capabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Title.ShouldBe("Title");
    }

    [Fact]
    public void Execute_EmptyTitle_ReturnsError()
    {
        var useCase = new SetMetadataUseCase();

        var result = useCase.Execute(string.Empty, "Description", _capabilities);

        result.IsFailure.ShouldBeTrue();
    }
}
