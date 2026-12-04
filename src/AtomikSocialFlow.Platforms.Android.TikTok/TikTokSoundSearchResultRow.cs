using System.Text.RegularExpressions;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>
/// Parses the OCR'd lines of one sound-search result row's text column (survey T5's fallback: title,
/// then artist, then an optional <c>"mm:ss • N posts"</c> duration line — validated against a real
/// screenshot, docs/tiktok-automation.md) into a <see cref="MusicCandidate" />. A long title wraps
/// across more than one OCR line (e.g. <c>"Godzilla Appears"</c> / <c>"[Terror Of M"</c>, cut off with
/// an ellipsis); every line before the artist is joined back into a single title.
/// </summary>
public static class TikTokSoundSearchResultRow
{
    private static readonly Regex _durationLinePattern = new(@"^\d{1,2}:\d{2}\s*[•·]", RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex _ellipsisSuffixPattern = new(@"\.{2,}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>Parses <paramref name="lines" /> (already ordered top-to-bottom, as
    /// <see cref="IScreenTextRecognizer.RecognizeAsync" /> returns them) into a candidate, or null when
    /// fewer than a title and an artist line could be found.</summary>
    public static MusicCandidate? Parse(IReadOnlyList<RecognizedTextLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        var texts = lines.Select(l => l.Text.Trim()).Where(t => t.Length > 0).ToList();
        if (texts.Count < 2)
        {
            return null;
        }

        var hasDuration = _durationLinePattern.IsMatch(texts[^1]);
        var contentLines = hasDuration ? texts.Take(texts.Count - 1).ToList() : texts;
        if (contentLines.Count < 2)
        {
            return null;
        }

        var artist = contentLines[^1].Trim();
        var title = StripTrailingEllipsis(string.Join(" ", contentLines.Take(contentLines.Count - 1))).Trim();
        if (title.Length == 0 || artist.Length == 0)
        {
            return null;
        }

        return new MusicCandidate($"{title}, {artist}", title, artist);
    }

    /// <summary>TikTok truncates a long title with an ellipsis ("…" or "..."); OCR reads it back
    /// literally, so it is stripped before matching (<see cref="TikTokMusicMatcher" />'s own truncated-
    /// title prefix matching handles the partial word this can still leave behind).</summary>
    private static string StripTrailingEllipsis(string value)
    {
        var trimmed = value.TrimEnd().TrimEnd('…');
        trimmed = _ellipsisSuffixPattern.Replace(trimmed, string.Empty);
        return trimmed.TrimEnd();
    }
}
