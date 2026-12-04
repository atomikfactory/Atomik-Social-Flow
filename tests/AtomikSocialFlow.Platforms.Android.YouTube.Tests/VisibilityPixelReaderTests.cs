using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

/// <summary>
/// FR-14 (docs/plan/09 §5.3, survey S20): the "Set visibility" picker exposes no text or checked state,
/// so <see cref="VisibilityPixelReader" /> is the only thing standing between the automation and
/// guessing. Row centre-Y values below (520/712/904) are the real Public/Unlisted/Private rows read from
/// <c>tests/Fixtures/youtube/21.37.47/VisibilityPicker</c> (bounds [0,426][1080,615] / [0,618][1080,807] /
/// [0,810][1080,999], each 189 px tall, centre = top + 94).
/// </summary>
public sealed class VisibilityPixelReaderTests
{
    private static readonly RgbPixel _dark = new(15, 15, 15);
    private static readonly RgbPixel _bright = new(241, 241, 241);

    private static readonly (string Label, int CentreY)[] _rows =
    [
        ("Public", 520),
        ("Unlisted", 712),
        ("Private", 904),
    ];

    [Fact]
    public void DetermineSelectedOption_OnlyPrivateBright_ReturnsPrivate()
    {
        var screenshot = FakeAdbClient.RawScreenshotWithPixels(
            1080, 2400, _dark, (new UiPoint(VisibilityPixelReader.RadioCentreX, 904), _bright));

        VisibilityPixelReader.DetermineSelectedOption(screenshot, _rows).ShouldBe("Private");
    }

    [Fact]
    public void DetermineSelectedOption_OnlyPublicBright_ReturnsPublic()
    {
        var screenshot = FakeAdbClient.RawScreenshotWithPixels(
            1080, 2400, _dark, (new UiPoint(VisibilityPixelReader.RadioCentreX, 520), _bright));

        VisibilityPixelReader.DetermineSelectedOption(screenshot, _rows).ShouldBe("Public");
    }

    [Fact]
    public void DetermineSelectedOption_OnlyUnlistedBright_ReturnsUnlisted()
    {
        var screenshot = FakeAdbClient.RawScreenshotWithPixels(
            1080, 2400, _dark, (new UiPoint(VisibilityPixelReader.RadioCentreX, 712), _bright));

        VisibilityPixelReader.DetermineSelectedOption(screenshot, _rows).ShouldBe("Unlisted");
    }

    [Fact]
    public void DetermineSelectedOption_NoRowBright_ReturnsNullRatherThanGuessing()
    {
        var screenshot = FakeAdbClient.SolidRawScreenshot(1080, 2400, _dark);

        VisibilityPixelReader.DetermineSelectedOption(screenshot, _rows).ShouldBeNull();
    }

    [Fact]
    public void DetermineSelectedOption_MoreThanOneRowBright_ReturnsNullRatherThanGuessing()
    {
        // Never actually observed on hardware, but the reader must not pick one arbitrarily if it happens.
        var screenshot = FakeAdbClient.RawScreenshotWithPixels(
            1080, 2400, _dark,
            (new UiPoint(VisibilityPixelReader.RadioCentreX, 520), _bright),
            (new UiPoint(VisibilityPixelReader.RadioCentreX, 904), _bright));

        VisibilityPixelReader.DetermineSelectedOption(screenshot, _rows).ShouldBeNull();
    }

    [Fact]
    public void DetermineSelectedOption_RowCentreOutsideCapture_ReturnsNull()
    {
        var screenshot = FakeAdbClient.SolidRawScreenshot(1080, 2400, _dark);
        var rowsWithOutOfBoundsEntry = new (string Label, int CentreY)[] { ("Private", 9999) };

        VisibilityPixelReader.DetermineSelectedOption(screenshot, rowsWithOutOfBoundsEntry).ShouldBeNull();
    }
}
