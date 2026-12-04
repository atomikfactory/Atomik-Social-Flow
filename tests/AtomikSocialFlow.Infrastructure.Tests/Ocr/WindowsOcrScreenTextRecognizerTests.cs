using System.Runtime.InteropServices.WindowsRuntime;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage;

namespace AtomikSocialFlow.Infrastructure.Tests.Ocr;

/// <summary>
/// Runs the real Windows OCR engine (no fake) against a committed, cropped screenshot of TikTok's
/// sound-search row 0 (docs/tiktok-automation.md's OCR search fallback) — the same real-device capture
/// the feature was validated against. <c>tiktok-sound-search-row0.png</c> is deliberately just the one
/// row (1080x215) to keep the asset small.
/// </summary>
[Trait("Category", "Windows")]
public sealed class WindowsOcrScreenTextRecognizerTests
{
    private static string Row0AssetPath => Path.Combine(AppContext.BaseDirectory, "Assets", "tiktok-sound-search-row0.png");

    // Row 0's real geometry, relative to the crop (which starts exactly at the row's own top-left):
    // cover thumbnail right edge 205, checkmark left edge 881, both padded 8 px; the note-glyph icon
    // TikTok draws before a currently-playing row's title sits at [236,34]-[278,76].
    private static readonly UiBounds _textColumn = new(213, 0, 873, 215);
    private static readonly UiBounds _noteIconMask = new(236, 34, 278, 76);

    [Fact]
    public async Task RecognizeAsync_Row0WithNoteIconMasked_ReadsGodzillaAndArtistCleanly()
    {
        var screenshot = await LoadRawScreenshotAsync(Row0AssetPath);
        var recognizer = new WindowsOcrScreenTextRecognizer();

        var result = await recognizer.RecognizeAsync(screenshot, _textColumn, [_noteIconMask], TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.Count.ShouldBe(3);
        result.Value[0].Text.ShouldBe("Godzilla");
        result.Value[1].Text.ShouldBe("Atomik Circus");
    }

    [Fact]
    public async Task RecognizeAsync_Row0WithoutMasking_TheNoteIconOcrsAsAStrayExtraLine()
    {
        // Validates the reason the mask exists at all: with the note glyph left unmasked, the engine
        // reads it as a spurious line of its own ahead of the real title, rather than clean "Godzilla".
        var screenshot = await LoadRawScreenshotAsync(Row0AssetPath);
        var recognizer = new WindowsOcrScreenTextRecognizer();

        var result = await recognizer.RecognizeAsync(screenshot, _textColumn, [], TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.Count.ShouldBeGreaterThan(3);
        result.Value.ShouldContain(line => line.Text == "Godzilla");
        result.Value[0].Text.ShouldNotBe("Godzilla");
    }

    [Fact]
    public async Task RecognizeAsync_LineBoundsAreOffsetIntoTheScreenshotsOwnCoordinateSpace()
    {
        var screenshot = await LoadRawScreenshotAsync(Row0AssetPath);
        var recognizer = new WindowsOcrScreenTextRecognizer();

        var result = await recognizer.RecognizeAsync(screenshot, _textColumn, [_noteIconMask], TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var godzillaLine = result.Value.Single(l => l.Text == "Godzilla");

        // The line's bounds must sit inside the requested region (not the (0,0)-relative crop the
        // engine itself sees) and be non-degenerate.
        godzillaLine.Bounds.Left.ShouldBeGreaterThanOrEqualTo(_textColumn.Left);
        godzillaLine.Bounds.Right.ShouldBeLessThanOrEqualTo(_textColumn.Right);
        godzillaLine.Bounds.Width.ShouldBeGreaterThan(0);
        godzillaLine.Bounds.Height.ShouldBeGreaterThan(0);
    }

    /// <summary>Decodes a PNG file into a <see cref="RawScreenshot" /> the same shape
    /// <c>IAdbClient.CaptureRawScreenshotAsync</c> produces (RGBA8, row-major).</summary>
    private static async Task<RawScreenshot> LoadRawScreenshotAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(path);
        using var stream = await file.OpenAsync(FileAccessMode.Read);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Rgba8, BitmapAlphaMode.Straight);

        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;
        var rgba = new byte[width * height * 4];
        bitmap.CopyToBuffer(rgba.AsBuffer());

        return new RawScreenshot(width, height, rgba);
    }
}
