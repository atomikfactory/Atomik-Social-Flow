using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>
/// Decides which option of YouTube's "Set visibility" picker is currently selected from a screenshot
/// (FR-14, survey S20, docs/plan/09-tiktok-instagram.md §5.3): the picker's option rows are NAF
/// <c>ViewGroup</c>s with no text or checked state anywhere in the accessibility tree, so selection can
/// only be read from a pixel — the selected radio's centre (<see cref="RadioCentreX" />, the row's
/// vertical centre) is bright (~241,241,241, dark theme) while the others are dark (~15,15,15). Pure
/// and side-effect free so the algorithm can be unit tested without a fake ADB round trip; the page
/// object (<c>PageObjects.VisibilityPickerScreen</c>) resolves each row's bounds from the current dump
/// and supplies the screenshot.
/// </summary>
public static class VisibilityPixelReader
{
    /// <summary>Horizontal pixel offset of every option row's radio glyph (survey S20; constant across rows).</summary>
    public const int RadioCentreX = 94;

    /// <summary>A pixel brighter than this (Rec. 601 luma) counts as the selected radio's fill.</summary>
    private const int FilledLumaThreshold = 128;

    /// <summary>Returns the label of the one row among <paramref name="rows" /> whose radio-centre pixel
    /// reads as filled, or null when zero or more than one row does (ambiguous — never guessed) or a
    /// row's centre point falls outside <paramref name="screenshot" />.</summary>
    public static string? DetermineSelectedOption(RawScreenshot screenshot, IReadOnlyList<(string Label, int CentreY)> rows)
    {
        ArgumentNullException.ThrowIfNull(screenshot);
        ArgumentNullException.ThrowIfNull(rows);

        var filled = new List<string>();
        foreach (var (label, centreY) in rows)
        {
            var pixel = screenshot.GetPixel(RadioCentreX, centreY);
            if (pixel is { } resolvedPixel && resolvedPixel.Luma > FilledLumaThreshold)
            {
                filled.Add(label);
            }
        }

        return filled.Count == 1 ? filled[0] : null;
    }
}
