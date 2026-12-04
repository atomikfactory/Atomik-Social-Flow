using System.Runtime.InteropServices.WindowsRuntime;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace AtomikSocialFlow.Infrastructure.Ocr;

/// <summary>
/// Reads text out of a screen region using Windows' built-in offline OCR (<c>Windows.Media.Ocr</c>,
/// the user's installed profile languages — <c>en-US</c> on this machine). Crops
/// <see cref="RawScreenshot" /> to the requested region, fills every mask rectangle with the region's
/// own background colour (sampled from its top-left corner, which is never inside a mask a caller
/// deliberately drew around a small icon), converts the result to a Bgra8 <see cref="SoftwareBitmap" />,
/// and hands it to <see cref="OcrEngine" />. Validated against TikTok's sound-search rows (survey T5):
/// without the mask, a small icon inside the text column OCRs as a stray character; cropping starting
/// exactly at the text's first pixel (rather than a few pixels before it) clips the first letter.
/// </summary>
public sealed class WindowsOcrScreenTextRecognizer : IScreenTextRecognizer
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<RecognizedTextLine>>> RecognizeAsync(
        RawScreenshot screenshot, UiBounds region, IReadOnlyList<UiBounds> maskRegions, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        ArgumentNullException.ThrowIfNull(maskRegions);

        var engine = OcrEngine.TryCreateFromUserProfileLanguages();
        if (engine is null)
        {
            return new Error(
                ScreenTextRecognitionErrorCodes.EngineUnavailable,
                "No OCR engine is available for this machine's installed languages (Windows.Media.Ocr.OcrEngine.TryCreateFromUserProfileLanguages returned null).");
        }

        cancellationToken.ThrowIfCancellationRequested();

#pragma warning disable CA1031 // WinRT/COM interop surfaces many undocumented exception types (COMException HRESULTs, etc.);
        // an OCR adapter must fail gracefully on all of them, not crash the caller (mirrors WindowsMediaVideoProbe).
        try
        {
            using var bitmap = BuildMaskedBitmap(screenshot, region, maskRegions);
            var result = await engine.RecognizeAsync(bitmap).AsTask(cancellationToken).ConfigureAwait(false);

            var lines = result.Lines
                .Select(line => ToRecognizedTextLine(line, region))
                .Where(line => line is not null)
                .Select(line => line!)
                .ToList();

            return Result<IReadOnlyList<RecognizedTextLine>>.Success(lines);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new Error(ScreenTextRecognitionErrorCodes.RecognitionFailed, $"OCR recognition failed: {ex.Message}");
        }
#pragma warning restore CA1031
    }

    /// <summary>Crops <paramref name="screenshot" /> to <paramref name="region" />, filling every mask
    /// rectangle (intersected with the region) with the colour sampled at the region's own top-left
    /// pixel, and wraps the result as a premultiplied Bgra8 <see cref="SoftwareBitmap" /> (the format
    /// <see cref="OcrEngine.RecognizeAsync(SoftwareBitmap)" /> requires).</summary>
    private static SoftwareBitmap BuildMaskedBitmap(RawScreenshot screenshot, UiBounds region, IReadOnlyList<UiBounds> maskRegions)
    {
        var width = Math.Max(1, region.Width);
        var height = Math.Max(1, region.Height);
        var background = screenshot.GetPixel(region.Left, region.Top) ?? default;

        var bgra = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            var sourceY = region.Top + y;
            for (var x = 0; x < width; x++)
            {
                var sourceX = region.Left + x;
                var pixel = IsMasked(sourceX, sourceY, maskRegions) ? background : screenshot.GetPixel(sourceX, sourceY) ?? background;

                var offset = ((y * width) + x) * 4;
                bgra[offset] = pixel.B;
                bgra[offset + 1] = pixel.G;
                bgra[offset + 2] = pixel.R;
                bgra[offset + 3] = 255;
            }
        }

        var bitmap = new SoftwareBitmap(BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
        bitmap.CopyFromBuffer(bgra.AsBuffer());
        return bitmap;
    }

    private static bool IsMasked(int x, int y, IReadOnlyList<UiBounds> maskRegions)
    {
        foreach (var mask in maskRegions)
        {
            if (x >= mask.Left && x < mask.Right && y >= mask.Top && y < mask.Bottom)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Unions an <see cref="OcrLine" />'s words' bounding rectangles (bitmap-local, i.e.
    /// relative to <paramref name="region" />'s own origin) and offsets the result back into
    /// <paramref name="region" />'s screenshot-absolute coordinate space. Null when the line carries no
    /// words (should not happen for a line the engine itself returned, guarded defensively).</summary>
    private static RecognizedTextLine? ToRecognizedTextLine(OcrLine line, UiBounds region)
    {
        if (line.Words.Count == 0)
        {
            return null;
        }

        var left = double.MaxValue;
        var top = double.MaxValue;
        var right = double.MinValue;
        var bottom = double.MinValue;
        foreach (var word in line.Words)
        {
            var rect = word.BoundingRect;
            left = Math.Min(left, rect.Left);
            top = Math.Min(top, rect.Top);
            right = Math.Max(right, rect.Right);
            bottom = Math.Max(bottom, rect.Bottom);
        }

        var bounds = new UiBounds(
            region.Left + (int)Math.Round(left),
            region.Top + (int)Math.Round(top),
            region.Left + (int)Math.Round(right),
            region.Top + (int)Math.Round(bottom));

        return new RecognizedTextLine(line.Text, bounds);
    }
}
