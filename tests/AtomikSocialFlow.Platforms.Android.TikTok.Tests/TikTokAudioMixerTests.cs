using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

/// <summary>
/// Geometry here is the real Pixel 11 Pro <c>vn8</c>/<c>vn9</c> SeekBar bounds (docs/plan/10 field bug):
/// 1080 px wide, 147 px tall, node bounds [16,Top][1080,Top+147], drawn track inset 42 px left / 43 px
/// right (x 58..1037). Using the real bounds (not the old tiny synthetic 101 px ones) is deliberate: it is
/// the only way these tests actually exercise the off-screen-tap bug
/// (<c>UiBounds.PointAtHorizontalFraction(1.0)</c> == bounds.Right == 1080, one past the last valid
/// column) and the track-vs-raw-bounds fraction bug that together produced the field failure.
/// </summary>
public sealed class TikTokAudioMixerTests
{
    private const string Serial = "ABCDEF01234567";
    private static readonly RgbPixel _white = new(255, 255, 255);
    private static readonly RgbPixel _red = new(254, 44, 85);
    private static readonly RgbPixel _emptyTrackGrey = new(242, 242, 242);

    private const int NodeLeft = 16;
    private const int NodeRight = 1080;
    private const int TrackLeft = 58;
    private const int TrackRight = 1037;
    private const int ThumbHalfWidth = 21;

    // T7: two SeekBars, no value text and no progress attribute -- a hand-built hierarchy stands in for
    // the (pixel-less) recorded VolumeSheet fixture, since the scan needs a screenshot to read from.
    private static readonly UiBounds _originalBounds = new(NodeLeft, 1703, NodeRight, 1850);
    private static readonly UiBounds _musicBounds = new(NodeLeft, 1961, NodeRight, 2108);

    private static UiHierarchy BuildVolumeSheetHierarchy()
    {
        var original = new UiNode(
            0, "android.widget.SeekBar", "com.zhiliaoapp.musically", "com.zhiliaoapp.musically:id/vn8", string.Empty, string.Empty,
            _originalBounds, false, true, false, false, false, false, false, []);
        var music = new UiNode(
            1, "android.widget.SeekBar", "com.zhiliaoapp.musically", "com.zhiliaoapp.musically:id/vn9", string.Empty, string.Empty,
            _musicBounds, false, true, false, false, false, false, false, []);
        var root = new UiNode(
            0, "hierarchy", string.Empty, string.Empty, string.Empty, string.Empty,
            default, false, true, false, false, false, false, false, [original, music]);
        return new UiHierarchy(root, 0, "<hierarchy/>");
    }

    /// <summary>A single screenshot depicting both sliders at once, in TikTok's real palette: red fill
    /// from <see cref="TrackLeft" /> to the thumb, the thumb itself left as background (white, exactly
    /// like the real device -- the thumb is never its own recognizable colour), then grey empty track out
    /// to <see cref="TrackRight" />. Reused both for the pre-tap track-extent scan and the post-tap
    /// read-back (the two sliders' bounds never move, so one screenshot models "the state the mixer would
    /// see" well enough for both reads).</summary>
    private static RawScreenshot BuildScreenshot(int originalPercent, int musicPercent)
    {
        var pixels = new List<(UiPoint Point, RgbPixel Colour)>();
        AddSliderPixels(pixels, _originalBounds, originalPercent);
        AddSliderPixels(pixels, _musicBounds, musicPercent);
        return FakeAdbClient.RawScreenshotWithPixels(NodeRight, _musicBounds.Bottom + 10, _white, pixels.ToArray());
    }

    private static void AddSliderPixels(List<(UiPoint, RgbPixel)> pixels, UiBounds bounds, int percent)
    {
        var y = bounds.Top + (bounds.Height / 2);
        var thumbCenter = TrackLeft + (int)Math.Round(percent / 100.0 * (TrackRight - TrackLeft));
        var filledEnd = thumbCenter - ThumbHalfWidth - 1;
        var emptyStart = thumbCenter + ThumbHalfWidth + 1;

        for (var x = TrackLeft; x <= Math.Min(filledEnd, TrackRight); x++)
        {
            pixels.Add((new UiPoint(x, y), _red));
        }

        for (var x = Math.Max(emptyStart, TrackLeft); x <= TrackRight; x++)
        {
            pixels.Add((new UiPoint(x, y), _emptyTrackGrey));
        }
    }

    private static UiDriver BuildDriver(FakeAdbClient adb) =>
        new(adb, new FakeClock(), TikTokSelectorCatalogLoader.Load().Value, Serial, NullLogger<UiDriver>.Instance);

    [Fact]
    public async Task ApplyAsync_DefaultMix_ScansBothSlidersWithinToleranceAndReportsApplied()
    {
        var adb = new FakeAdbClient { RawScreenshot = BuildScreenshot(100, 30) };
        var hierarchy = BuildVolumeSheetHierarchy();
        adb.EnqueueHierarchy(hierarchy); // resolve original slider
        adb.EnqueueHierarchy(hierarchy); // resolve original slider for read-back
        adb.EnqueueHierarchy(hierarchy); // resolve music slider
        adb.EnqueueHierarchy(hierarchy); // resolve music slider for read-back

        var driver = BuildDriver(adb);
        var mixer = new TikTokAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var applied = result.Value.ShouldBeOfType<AudioMixOutcome.Applied>();
        applied.VerifiedMix.OriginalVolume.Value.ShouldBeInRange(97, 100);
        applied.VerifiedMix.AddedMusicVolume.Value.ShouldBeInRange(27, 33);
        adb.Taps.Count.ShouldBe(2);
    }

    /// <summary>Reproduces the field bug's exact geometry (docs/plan/10): AudioMix.Default is
    /// Original=100%/Sound=30%, tapped against the real Pixel 11 vn8/vn9 bounds. Both taps must land
    /// strictly inside the screen (never at x == 1080, the off-screen column
    /// <c>UiBounds.PointAtHorizontalFraction(1.0)</c> used to produce) and on the *drawn track*'s fraction,
    /// not the raw SeekBar bounds' -- 58 + fraction * 979, not 16 + fraction * 1064.
    ///
    /// Baked at (50, 0) rather than the (100, 30) target: the pre-tap scan reads whatever the slider was
    /// *already* showing before this tap (the same screenshot a real run would capture first), and a
    /// non-edge prior value gives that scan both a filled and an empty run to read the track's exact
    /// edges from directly -- at 100%/0% themselves there is no filled or no empty run to read, so the
    /// scan has to mirror the other side's inset instead, which is exactly as correct as the real device's
    /// own inset is symmetric (off by the observed 1 px between the 42 px left and 43 px right insets).</summary>
    [Fact]
    public async Task ApplyAsync_DefaultMix_TapsLandOnTheDrawnTrackNeverOffScreen()
    {
        var adb = new FakeAdbClient { RawScreenshot = BuildScreenshot(50, 0) };
        var hierarchy = BuildVolumeSheetHierarchy();
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);

        var driver = BuildDriver(adb);
        var mixer = new TikTokAudioMixer();

        await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        adb.Taps.Count.ShouldBe(2);
        var originalTap = adb.Taps[0];
        var musicTap = adb.Taps[1];

        originalTap.X.ShouldBeLessThanOrEqualTo(TrackRight); // fraction 1.0 -> at most the drawn track's right edge (1037).
        originalTap.X.ShouldBeLessThan(NodeRight); // never x >= screen width (1080).
        musicTap.X.ShouldBeInRange(350, 354); // fraction 0.3 -> ~352 == 58 + 0.3 * 979.
    }

    [Fact]
    public async Task ApplyAsync_ScanDisagreesWithTargetBeyondTolerance_ReturnsUnverifiedWithObserved()
    {
        // The taps happened, but the scan reads back a different value than requested (e.g. the tap
        // landed slightly off, or the slider snapped differently than expected).
        var adb = new FakeAdbClient { RawScreenshot = BuildScreenshot(100, 80) };
        var hierarchy = BuildVolumeSheetHierarchy();
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);

        var driver = BuildDriver(adb);
        var mixer = new TikTokAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var unverified = result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>();
        unverified.Observed.ShouldNotBeNull();
        unverified.Observed!.AddedMusicVolume.Value.ShouldBeInRange(77, 83);
    }

    [Fact]
    public async Task ApplyAsync_ScreenshotCaptureFails_ReturnsUnverifiedRatherThanFailing()
    {
        var adb = new FakeAdbClient(); // RawScreenshot left null -> CaptureRawScreenshotAsync fails
        var hierarchy = BuildVolumeSheetHierarchy();
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);

        var driver = BuildDriver(adb);
        var mixer = new TikTokAudioMixer();

        var result = await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var unverified = result.Value.ShouldBeOfType<AudioMixOutcome.Unverified>();
        unverified.Observed.ShouldBeNull();
        unverified.Reason.ShouldContain("accessibility tree");
    }

    /// <summary>Even with no screenshot at all to scan for the drawn track's extents, the pre-tap fallback
    /// heuristic (inset proportional to the SeekBar's height, 42/147 on this device -- docs/tiktok-automation.md)
    /// must still clamp the tap inside the screen rather than reproducing the field bug's off-screen tap.</summary>
    [Fact]
    public async Task ApplyAsync_ScreenshotCaptureFails_StillTapsInsideTheScreenUsingTheFallbackHeuristic()
    {
        var adb = new FakeAdbClient();
        var hierarchy = BuildVolumeSheetHierarchy();
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);
        adb.EnqueueHierarchy(hierarchy);

        var driver = BuildDriver(adb);
        var mixer = new TikTokAudioMixer();

        await mixer.ApplyAsync(driver, AudioMix.Default, CancellationToken.None);

        adb.Taps.Count.ShouldBe(2);
        foreach (var tap in adb.Taps)
        {
            tap.X.ShouldBeLessThan(NodeRight);
            tap.X.ShouldBeGreaterThanOrEqualTo(NodeLeft);
        }
    }
}
