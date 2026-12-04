using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

public sealed class YouTubeAudioMixerTests
{
    private const string Serial = "ABCDEF01234567";

    private static string FixturePath(string screen) =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube", "21.37.42", screen, "hierarchy.xml");

    private static UiDriver BuildDriver(FakeAdbClient adb) =>
        new(adb, new FakeClock(), YouTubeSelectorCatalogLoader.Load().Value, Serial, NullLogger<UiDriver>.Instance);

    [Fact]
    public async Task ApplyAsync_DefaultMix_TapsOnlyTheMusicSliderAndVerifies()
    {
        var adb = new FakeAdbClient();
        var beforeAdjustment = FixtureLoader.LoadHierarchy(FixturePath("VolumeSheet"));
        var afterAdjustment = FixtureLoader.LoadHierarchy(FixturePath("VolumeSheetAdjusted"));

        // Original-track read (100%, already matches -> no tap), then: music read (100%), slider
        // resolve, tap, re-read (now 30%, matches -> done).
        adb.EnqueueHierarchy(beforeAdjustment);
        adb.EnqueueHierarchy(beforeAdjustment);
        adb.EnqueueHierarchy(beforeAdjustment);
        adb.EnqueueHierarchy(afterAdjustment);

        var driver = BuildDriver(adb);
        var mixer = new YouTubeAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var applied = result.Value.ShouldBeOfType<AudioMixOutcome.Applied>();
        applied.VerifiedMix.OriginalVolume.Value.ShouldBe(100);
        applied.VerifiedMix.AddedMusicVolume.Value.ShouldBe(30);

        // Exactly one tap: the music slider (original was already correct).
        adb.Taps.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task ApplyAsync_SliderNeverConverges_ReturnsUnverified()
    {
        var adb = new FakeAdbClient();
        var stuckAt100 = FixtureLoader.LoadHierarchy(FixturePath("VolumeSheet"));

        // Original read (100%, matches). Music: read, then 3 correction attempts, each re-read still 100%.
        adb.EnqueueHierarchy(stuckAt100);
        for (var i = 0; i < 1 + (3 * 2); i++)
        {
            adb.EnqueueHierarchy(stuckAt100);
        }

        var driver = BuildDriver(adb);
        var mixer = new YouTubeAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var unverified = result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>();
        unverified.Observed!.AddedMusicVolume.Value.ShouldBe(100);
        adb.Taps.Count.ShouldBe(3);
    }
}
