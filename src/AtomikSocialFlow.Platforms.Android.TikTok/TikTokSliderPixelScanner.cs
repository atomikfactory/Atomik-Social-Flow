using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>
/// Reads a TikTok volume slider's thumb position from a raw screenshot (T7: the "Original"/"Sound"
/// <c>SeekBar</c>s carry no value text and no progress attribute, so the accessibility tree cannot
/// answer "what percentage is this set to"). TikTok's <c>SeekBar</c> draws its track and thumb inset
/// from the node's own bounds by its Android <c>AbsSeekBar</c> padding (measured on a Pixel 11 Pro,
/// 1080x2410 @ 420 dpi, TikTok 46.9.3: bounds [16,1703][1080,1850], drawn track x 58..1037 -- a 42/43 px
/// inset against 147 px of bounds height, docs/plan/10). Scans the slider's vertical centre line and
/// classifies each pixel as TikTok's red fill (~(254,44,85)) or the light-grey empty track
/// (~(242,242,242) -- <b>not</b> the white background/thumb, which are visually identical and therefore
/// never classified at all: the thumb's position is only ever inferred as the gap between the last
/// filled pixel and the first empty pixel after it). Reports the thumb's centre as a fraction of the
/// *drawn track* (the filled/empty runs' own extents), not the raw <c>SeekBar</c> bounds -- tapping at a
/// bounds fraction misses the target by however wide the padding is (docs/plan/10's field bug: a 0.3
/// bounds-fraction tap landed at ~28% of the drawn track). Returns null (never a guess) when nothing
/// recognizable is found, e.g. an unrecognized dark theme's palette.
/// </summary>
public static class TikTokSliderPixelScanner
{
    private static readonly RgbPixel _filledReference = new(254, 44, 85);

    /// <summary>Euclidean RGB distance under which a pixel counts as the red fill. The measured
    /// antialiased edge between the fill and the thumb never exceeds ~25 (e.g. (231,40,77)); 60 leaves
    /// a wide margin while still rejecting the empty track's grey (~253) and the thumb/background's
    /// white (~253).</summary>
    private const double FilledMaxDistance = 60;

    /// <summary>The empty track's measured grey ranges 231..242 (solid track) down through a few
    /// antialiased pixels as low as 231 blending from the thumb; 200 leaves margin below that without
    /// reaching into any real fill or background colour.</summary>
    private const int EmptyMinChannel = 200;

    /// <summary>The empty track never exceeds 242 in its solid run; 247 leaves a few pixels of margin
    /// without reaching the white background/thumb (255) or the reddish antialiasing pixels above it.</summary>
    private const int EmptyMaxChannel = 247;

    /// <summary>The empty track's grey is always R==G==B (spread 0) in every measured sample, including
    /// its antialiased pixels; 20 leaves margin while still rejecting the pink antialiasing artifacts
    /// next to the thumb (spread 45-63) and the reddish fill-to-thumb antialiasing (spread 150+).</summary>
    private const int EmptyMaxSpread = 20;

    /// <summary>Fraction of a SeekBar's own bounds height that its drawn track is inset on each side,
    /// measured on the Pixel 11 Pro fixture (42 px inset / 147 px bounds height). Used only as the
    /// tap-geometry fallback (<see cref="TikTokAudioMixer"/>) when a pre-tap screenshot scan is
    /// unavailable -- the real, per-capture inset is always preferred when a scan succeeds.</summary>
    public const double AssumedInsetFractionOfHeight = 42.0 / 147.0;

    /// <summary>The drawn track's left/right x-coordinates -- the padded, "available width" region
    /// Android's <c>AbsSeekBar</c> maps touches and the thumb's position against, not the raw <c>SeekBar</c>
    /// node's bounds.</summary>
    public readonly record struct TrackExtents(int Left, int Right)
    {
        /// <summary>Width of the drawn track in pixels.</summary>
        public int Width => Right - Left;
    }

    /// <summary>Scans <paramref name="bounds" />'s vertical centre line in <paramref name="screenshot" />
    /// and returns the drawn track's left/right extents, or null when neither a filled nor an empty run
    /// was found at all. Used by <see cref="TikTokAudioMixer" /> before tapping, so the tap lands on the
    /// drawn track's fraction rather than the raw bounds'.</summary>
    public static TrackExtents? TryScanTrackExtents(RawScreenshot screenshot, UiBounds bounds) =>
        Scan(screenshot, bounds)?.Extents;

    /// <summary>Scans <paramref name="bounds" />'s vertical centre line in <paramref name="screenshot" />
    /// and returns the thumb's fraction along the drawn track (0 = left/0%, 1 = right/100%), or null when
    /// the scan found nothing unambiguous.</summary>
    public static double? TryScanFraction(RawScreenshot screenshot, UiBounds bounds)
    {
        var scan = Scan(screenshot, bounds);
        if (scan is not { } result || result.Extents.Width <= 0)
        {
            return null;
        }

        var fraction = (result.ThumbCenter - result.Extents.Left) / (double)result.Extents.Width;
        return Math.Clamp(fraction, 0d, 1d);
    }

    private readonly record struct ScanResult(TrackExtents Extents, double ThumbCenter);

    private static ScanResult? Scan(RawScreenshot screenshot, UiBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        if (bounds.Width <= 1)
        {
            return null;
        }

        var y = bounds.Top + (bounds.Height / 2);
        int? firstFilledX = null;
        int? lastFilledX = null;
        int? firstEmptyX = null;
        int? lastEmptyX = null;
        int? firstEmptyAfterFilledX = null;

        for (var x = bounds.Left; x < bounds.Right; x++)
        {
            if (screenshot.GetPixel(x, y) is not { } pixel)
            {
                continue;
            }

            if (IsFilled(pixel))
            {
                firstFilledX ??= x;
                lastFilledX = x;
            }
            else if (IsEmpty(pixel))
            {
                firstEmptyX ??= x;
                lastEmptyX = x;
                if (lastFilledX is not null)
                {
                    firstEmptyAfterFilledX ??= x;
                }
            }
        }

        if (firstFilledX is null && firstEmptyX is null)
        {
            return null; // Nothing recognizable at all (e.g. an unrecognized dark theme) -- Unverified.
        }

        // The drawn track's true left/right edges come straight off whichever run reaches them: the
        // filled run always starts exactly at the left edge once any of it is visible (target > 0%), and
        // the empty run always ends exactly at the right edge once any of it is visible (target < 100%).
        // At either extreme the thumb itself covers that edge, so the unobstructed side's inset is
        // mirrored onto the other (measured 42 px left / 43 px right on the Pixel 11 -- close enough that
        // mirroring never puts a re-derived edge off by more than a pixel or two).
        int trackLeft;
        int trackRight;
        if (firstFilledX is { } left && lastEmptyX is { } right)
        {
            trackLeft = left;
            trackRight = right;
        }
        else if (firstFilledX is { } leftOnly)
        {
            trackLeft = leftOnly;
            trackRight = bounds.Right - (leftOnly - bounds.Left);
        }
        else
        {
            trackRight = lastEmptyX!.Value;
            trackLeft = bounds.Left + (bounds.Right - trackRight);
        }

        double thumbCenter;
        if (lastFilledX is { } lf && firstEmptyAfterFilledX is { } fe)
        {
            thumbCenter = (lf + fe) / 2.0;
        }
        else if (firstFilledX is null)
        {
            thumbCenter = trackLeft; // 0%: nothing but empty track was found -- thumb at the left edge.
        }
        else if (firstEmptyX is null)
        {
            thumbCenter = trackRight; // 100%: nothing but filled track was found -- thumb at the right edge.
        }
        else
        {
            return null; // Degenerate pattern (e.g. empty before any filled pixel) -- Unverified.
        }

        return new ScanResult(new TrackExtents(trackLeft, trackRight), thumbCenter);
    }

    private static bool IsFilled(RgbPixel p) => Distance(p, _filledReference) <= FilledMaxDistance;

    private static bool IsEmpty(RgbPixel p) =>
        p.R is >= EmptyMinChannel and <= EmptyMaxChannel && Spread(p) <= EmptyMaxSpread;

    private static int Spread(RgbPixel p) => Math.Max(p.R, Math.Max(p.G, p.B)) - Math.Min(p.R, Math.Min(p.G, p.B));

    private static double Distance(RgbPixel a, RgbPixel b) =>
        Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2));
}
