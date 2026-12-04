namespace AtomikSocialFlow.Domain.Tests;

public sealed class DeviceInfoTests
{
    [Fact]
    public void Constructor_StoresAllFields()
    {
        var device = new DeviceInfo("ABCDEF01234567", "Pixel 8", "Google", "17", 37, DeviceState.Device, "1");

        device.Serial.ShouldBe("ABCDEF01234567");
        device.Model.ShouldBe("Pixel 8");
        device.Manufacturer.ShouldBe("Google");
        device.AndroidVersion.ShouldBe("17");
        device.SdkLevel.ShouldBe(37);
        device.State.ShouldBe(DeviceState.Device);
        device.TransportId.ShouldBe("1");
    }

    [Fact]
    public void States_IncludesAllExpectedValues()
    {
        Enum.IsDefined(DeviceState.Device).ShouldBeTrue();
        Enum.IsDefined(DeviceState.Unauthorized).ShouldBeTrue();
        Enum.IsDefined(DeviceState.Offline).ShouldBeTrue();
        Enum.IsDefined(DeviceState.NoPermissions).ShouldBeTrue();
        Enum.IsDefined(DeviceState.Unknown).ShouldBeTrue();
    }
}

public sealed class DeviceVideoReferenceTests
{
    [Fact]
    public void Constructor_StoresAllFields()
    {
        var reference = new DeviceVideoReference("/sdcard/Movies/AtomikSocialFlow/a.mp4", "123", "content://media/123", 1024);

        reference.RemotePath.ShouldBe("/sdcard/Movies/AtomikSocialFlow/a.mp4");
        reference.MediaStoreId.ShouldBe("123");
        reference.ContentUri.ShouldBe("content://media/123");
        reference.SizeBytes.ShouldBe(1024);
    }
}

public sealed class ShortDraftTests
{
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
        VideoConstraints: VideoConstraintsTests.YouTubeShorts);

    private static readonly PlatformCapabilities _noMusicCapabilities = _youTubeCapabilities with { SupportsMusicSelection = false };

    private static VideoAsset MakeVideo() =>
        new("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");

    private static PublishMetadata MakeMetadata(PlatformCapabilities capabilities) =>
        PublishMetadata.Create("Title", "Description", capabilities).Value;

    [Fact]
    public void Create_ValidInputs_Succeeds()
    {
        var track = new MusicTrack("id-1", "Artist", "Title");
        var music = MusicSelection.Create(track, MusicSelectionMode.Automatic);

        var result = ShortDraft.Create(
            Platform.YouTube, MakeVideo(), music, AudioMix.Default, MakeMetadata(_youTubeCapabilities), _youTubeCapabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Platform.ShouldBe(Platform.YouTube);
        result.Value.Music.ShouldBe(music);
    }

    [Fact]
    public void Create_NoMusicSelected_Succeeds()
    {
        var result = ShortDraft.Create(
            Platform.YouTube, MakeVideo(), null, AudioMix.Default, MakeMetadata(_youTubeCapabilities), _youTubeCapabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Music.ShouldBeNull();
    }

    [Fact]
    public void Create_PlatformDoesNotMatchCapabilities_ReturnsError()
    {
        var result = ShortDraft.Create(
            Platform.Instagram, MakeVideo(), null, AudioMix.Default, MakeMetadata(_youTubeCapabilities), _youTubeCapabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("ShortDraft.PlatformMismatch");
    }

    [Fact]
    public void Create_MusicSelectedButCapabilityDisabled_ReturnsError()
    {
        var track = new MusicTrack("id-1", "Artist", "Title");
        var music = MusicSelection.Create(track, MusicSelectionMode.Automatic);

        var result = ShortDraft.Create(
            Platform.YouTube, MakeVideo(), music, AudioMix.Default, MakeMetadata(_noMusicCapabilities), _noMusicCapabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("ShortDraft.MusicNotSupported");
    }
}
