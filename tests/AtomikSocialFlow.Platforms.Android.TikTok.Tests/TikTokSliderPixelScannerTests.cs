using System.Globalization;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

/// <summary>
/// Uses the real palette measured on a Pixel 11 Pro (1080x2410 @ 420 dpi, TikTok 46.9.3; see
/// <c>tests/Fixtures/tiktok/46.9.3/VolumeSheet/pixel-scan.txt</c> and docs/tiktok-automation.md's audio-mix
/// section) rather than the synthetic grey-200 palette this file used to use -- that palette never occurs
/// on the device and hid the bug where <c>IsThumb</c> also matched the empty track. Two things are true of
/// every row on this SeekBar: the white thumb is visually identical to the white background (so it is never
/// classified as its own colour -- only inferred as the gap between the filled and empty runs), and the
/// drawn track itself is inset from the node's own bounds by TikTok's <c>SeekBar</c> padding (~42/43 px on
/// a 147 px tall bounds here), so every fraction is reported against the drawn track, not the raw bounds.
/// </summary>
public sealed class TikTokSliderPixelScannerTests
{
    private static readonly RgbPixel _white = new(255, 255, 255);
    private static readonly RgbPixel _red = new(254, 44, 85);
    private static readonly RgbPixel _emptyTrackGrey = new(242, 242, 242);
    private static readonly RgbPixel _unrecognizedDarkTheme = new(20, 20, 20);

    // The real vn8 ("Original") SeekBar's bounds from the same capture as the fixture below: 1080 px
    // wide, 147 px tall, drawn track x 58..1037 (a 42 px left / 43 px right inset).
    private const int Left = 16;
    private const int Right = 1080;
    private const int Top = 1703;
    private const int Bottom = 1850;
    private static readonly UiBounds _bounds = new(Left, Top, Right, Bottom);
    private const int TrackLeft = 58;
    private const int TrackRight = 1037;
    private const int ThumbHalfWidth = 21; // Measured thumb width ~42 px (survey T7 / docs/plan/10).

    /// <summary>Builds one realistic SeekBar row at <paramref name="percent" />: red fill from
    /// <see cref="TrackLeft" /> up to the thumb, an (implicitly white, same as the background) gap for the
    /// thumb itself, then grey empty track out to <see cref="TrackRight" /> -- the same shape the real
    /// device draws (pixel-scan.txt), just without its few single-pixel antialiasing artifacts.</summary>
    private static RawScreenshot BuildRow(int percent)
    {
        var y = _bounds.Top + (_bounds.Height / 2);
        var thumbCenter = TrackLeft + (int)Math.Round(percent / 100.0 * (TrackRight - TrackLeft));
        var filledEnd = thumbCenter - ThumbHalfWidth - 1;
        var emptyStart = thumbCenter + ThumbHalfWidth + 1;

        var pixels = new List<(UiPoint Point, RgbPixel Colour)>();
        for (var x = TrackLeft; x <= Math.Min(filledEnd, TrackRight); x++)
        {
            pixels.Add((new UiPoint(x, y), _red));
        }

        for (var x = Math.Max(emptyStart, TrackLeft); x <= TrackRight; x++)
        {
            pixels.Add((new UiPoint(x, y), _emptyTrackGrey));
        }

        return FakeAdbClient.RawScreenshotWithPixels(Right, Bottom + 10, _white, pixels.ToArray());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(100)]
    public void TryScanFraction_RealisticPalette_ReadsBackThePercentItWasBuiltAt(int percent)
    {
        var screenshot = BuildRow(percent);

        var fraction = TikTokSliderPixelScanner.TryScanFraction(screenshot, _bounds);

        fraction.ShouldNotBeNull();
        (fraction!.Value * 100).ShouldBe(percent, 2.0);
    }

    [Fact]
    public void TryScanFraction_UnknownDarkThemePalette_ReturnsNullRatherThanGuessing()
    {
        var screenshot = FakeAdbClient.SolidRawScreenshot(Right, Bottom + 10, _unrecognizedDarkTheme);

        var fraction = TikTokSliderPixelScanner.TryScanFraction(screenshot, _bounds);

        fraction.ShouldBeNull();
    }

    [Fact]
    public void TryScanFraction_DegenerateBounds_ReturnsNull()
    {
        var screenshot = BuildRow(50);

        var fraction = TikTokSliderPixelScanner.TryScanFraction(screenshot, new UiBounds(5, 0, 5, 10));

        fraction.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(100)]
    public void TryScanTrackExtents_RealisticPalette_ReturnsTheDrawnTrackNotTheRawBounds(int percent)
    {
        var screenshot = BuildRow(percent);

        var extents = TikTokSliderPixelScanner.TryScanTrackExtents(screenshot, _bounds);

        extents.ShouldNotBeNull();
        extents!.Value.Left.ShouldBeInRange(TrackLeft - 2, TrackLeft + 2);
        extents.Value.Right.ShouldBeInRange(TrackRight - 2, TrackRight + 2);
    }

    [Fact]
    public void TryScanTrackExtents_UnknownDarkThemePalette_ReturnsNull()
    {
        var screenshot = FakeAdbClient.SolidRawScreenshot(Right, Bottom + 10, _unrecognizedDarkTheme);

        var extents = TikTokSliderPixelScanner.TryScanTrackExtents(screenshot, _bounds);

        extents.ShouldBeNull();
    }

    /// <summary>The exact two scanlines recorded on the user's Pixel 11 Pro (docs/plan/10) after a run set
    /// Original=100%/Sound=30%: this is the capture the old scanner misread as "50%/50%" (root cause: the
    /// tap for the Sound slider landed at the raw-bounds fraction, not the drawn-track fraction, and
    /// <c>IsThumb</c> matched the empty track too). Original was untouched by the bug (its tap fraction of
    /// 1.0 still happened to read back near 50% by coincidence of the old code's own math) but is asserted
    /// here anyway as a real-palette regression check; Sound is the one that actually reproduces the bug.</summary>
    [Theory]
    [InlineData("Original", 1776, 50)]
    [InlineData("Sound", 2034, 29)]
    public void TryScanFraction_RealDeviceCapture_ReadsBackTheObservedPercent(string label, int y, int expectedPercent)
    {
        var screenshot = LoadFixtureScreenshot(label, y);
        var bounds = new UiBounds(Left, y - 73, Right, y + 74); // centre-y = Top + Height/2 with Height=147.

        var fraction = TikTokSliderPixelScanner.TryScanFraction(screenshot, bounds);

        fraction.ShouldNotBeNull();
        (fraction!.Value * 100).ShouldBe(expectedPercent, 2.0);
    }

    /// <summary>Parses the run-length-encoded scanline labelled <paramref name="label" /> out of
    /// <c>tests/Fixtures/tiktok/46.9.3/VolumeSheet/pixel-scan.txt</c> (format documented in that file's
    /// header) and builds a <see cref="RawScreenshot" /> containing just that one row at
    /// <paramref name="expectedY" />.</summary>
    private static RawScreenshot LoadFixtureScreenshot(string label, int expectedY)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tiktok", "46.9.3", "VolumeSheet", "pixel-scan.txt");
        foreach (var line in File.ReadAllLines(path))
        {
            if (line.Length == 0 || line[0] == '#')
            {
                continue;
            }

            var tokens = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (!string.Equals(tokens[0], label, StringComparison.Ordinal))
            {
                continue;
            }

            var y = int.Parse(tokens[1], NumberStyles.Integer, CultureInfo.InvariantCulture);
            y.ShouldBe(expectedY);
            var width = int.Parse(tokens[2], NumberStyles.Integer, CultureInfo.InvariantCulture);

            var pixels = new List<(UiPoint Point, RgbPixel Colour)>();
            var x = 0;
            for (var i = 3; i < tokens.Length; i++)
            {
                var runParts = tokens[i].Split('*');
                var rgbParts = runParts[0].Split(',');
                var colour = new RgbPixel(
                    byte.Parse(rgbParts[0], NumberStyles.Integer, CultureInfo.InvariantCulture),
                    byte.Parse(rgbParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture),
                    byte.Parse(rgbParts[2], NumberStyles.Integer, CultureInfo.InvariantCulture));
                var count = int.Parse(runParts[1], NumberStyles.Integer, CultureInfo.InvariantCulture);
                for (var n = 0; n < count; n++)
                {
                    pixels.Add((new UiPoint(x, y), colour));
                    x++;
                }
            }

            x.ShouldBe(width);
            return FakeAdbClient.RawScreenshotWithPixels(width, y + 1, new RgbPixel(0, 0, 0), pixels.ToArray());
        }

        throw new InvalidOperationException($"pixel-scan.txt has no row labelled '{label}'.");
    }
}
