using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.Persistence;

public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();

    private string FilePath => Path.Combine(_directory, "settings.json");

    private JsonSettingsStore CreateStore() => new(FilePath, _clock, NullLogger<JsonSettingsStore>.Instance);

    [Fact]
    public async Task LoadAsync_NoFile_ReturnsDefaults()
    {
        var store = CreateStore();

        var result = await store.LoadAsync(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        // AppSettings.ValidationOverrides is a plain Dictionary (reference-equal, not value-equal), so a
        // property-by-property comparison is used instead of a single record ShouldBe.
        var defaults = AppSettings.CreateDefault();
        result.Value.AdbPathOverride.ShouldBe(defaults.AdbPathOverride);
        result.Value.DefaultAudioMix.ShouldBe(defaults.DefaultAudioMix);
        result.Value.LastDeviceSerial.ShouldBe(defaults.LastDeviceSerial);
        result.Value.ValidationOverrides.ShouldBeEmpty();
        result.Value.LastPlatforms.ShouldBe([Platform.YouTube]);
        result.Value.LastFinish.ShouldBe(RunFinish.StopAtReview);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTrips()
    {
        var store = CreateStore();
        var settings = new AppSettings(
            "C:\\custom\\adb.exe",
            new AudioMix(new Percentage(80), new Percentage(20)),
            "SERIAL123",
            new Dictionary<Platform, VideoConstraints>
            {
                [Platform.YouTube] = new(["mp4"], TimeSpan.FromSeconds(180), 2_000_000_000, 720, AspectRatio.FromDimensions(9, 16), true),
            });

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);
        var reloaded = CreateStore();
        var result = await reloaded.LoadAsync(TestContext.Current.CancellationToken);

        result.Value.AdbPathOverride.ShouldBe("C:\\custom\\adb.exe");
        result.Value.DefaultAudioMix.ShouldBe(settings.DefaultAudioMix);
        result.Value.LastDeviceSerial.ShouldBe("SERIAL123");
        result.Value.ValidationOverrides[Platform.YouTube].AllowedContainers.ShouldBe(["mp4"]);
        result.Value.ValidationOverrides[Platform.YouTube].PreferredAspectRatio.ShouldBe(AspectRatio.FromDimensions(9, 16));
        result.Value.ValidationOverrides[Platform.YouTube].MinShortSide.ShouldBe(720);
    }

    [Fact]
    public async Task SaveAsync_ThenLoadAsync_RoundTrips_LastPlatformsAndFinish()
    {
        var store = CreateStore();
        var settings = AppSettings.CreateDefault() with
        {
            LastPlatforms = new[] { Platform.Instagram, Platform.YouTube },
            LastFinish = RunFinish.SaveDraft,
        };

        await store.SaveAsync(settings, TestContext.Current.CancellationToken);
        var reloaded = CreateStore();
        var result = await reloaded.LoadAsync(TestContext.Current.CancellationToken);

        result.Value.LastPlatforms.ShouldBe([Platform.Instagram, Platform.YouTube]);
        result.Value.LastFinish.ShouldBe(RunFinish.SaveDraft);
    }

    [Fact]
    public async Task LoadAsync_PartialFile_MergesMissingFieldsWithDefaults()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath,
            """{ "schemaVersion": 1, "data": { "lastDeviceSerial": "ABC123" } }""",
            TestContext.Current.CancellationToken);
        var store = CreateStore();

        var result = await store.LoadAsync(TestContext.Current.CancellationToken);

        result.Value.LastDeviceSerial.ShouldBe("ABC123");
        result.Value.AdbPathOverride.ShouldBeNull();
        result.Value.DefaultAudioMix.ShouldBe(AudioMix.Default);
        result.Value.DiscardExistingDraftOnEntry.ShouldBeFalse();
        // A file predating LastPlatforms/LastFinish (or one that just omits them) must still resolve
        // to the same defaults CreateDefault() gives a brand-new install (backward compatibility).
        result.Value.LastPlatforms.ShouldBe([Platform.YouTube]);
        result.Value.LastFinish.ShouldBe(RunFinish.StopAtReview);
    }

    [Fact]
    public async Task LoadAsync_AudioMixValueOutOfRange_FallsBackToDefaultMixButKeepsRestOfFile()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(
            FilePath,
            """{ "schemaVersion": 1, "data": { "lastDeviceSerial": "KEEP-ME", "defaultAudioMix": { "originalVolume": 150, "addedMusicVolume": 20 } } }""",
            TestContext.Current.CancellationToken);
        var store = CreateStore();

        var result = await store.LoadAsync(TestContext.Current.CancellationToken);

        result.Value.DefaultAudioMix.ShouldBe(AudioMix.Default);
        result.Value.LastDeviceSerial.ShouldBe("KEEP-ME");
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
