using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>
/// Parses one YouTube sound search result row's accessibility content description, of the form
/// <c>"&lt;title&gt;, &lt;channel&gt;, &lt;duration&gt;[, &lt;usage count&gt; Shorts], Play a preview"</c>
/// (survey S8, refined 2026-09-22 after hardware run 2026-09-22 exposed rows carrying a trailing usage
/// count, e.g. <c>"September, Earth, Wind &amp; Fire, 1 minute, 159K Shorts, Play a preview"</c> and
/// <c>"misery., pupsies, 1 minute, 30 seconds, 2M Shorts, Play a preview"</c>). The title may itself
/// contain commas, so parsing works from the right: the last segment is the fixed "Play a preview"
/// (or, for an already-tapped row, "Stop the preview") suffix; before that, an optional "&lt;count&gt;
/// Shorts" usage segment (e.g. "159K Shorts", "9.5K Shorts", "2M Shorts") is dropped if present; before
/// that, one or two segments matching a duration word ("1 minute", "45 seconds", or both together as
/// "1 minute, 30 seconds") are the duration; the segment before that is the channel; everything
/// remaining is the title.
/// </summary>
public static class SoundResultRow
{
    private const int MaxDurationSegments = 2;

    private static readonly Regex _shortsUsagePattern = new(
        @"^[0-9][0-9.,]*[KM]?\s+Shorts$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex _durationSegmentPattern = new(
        @"^\d+\s+(minute|minutes|second|seconds)$", RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Parses <paramref name="rowContentDescription" /> into a <see cref="MusicCandidate" />,
    /// or null when it does not have at least the title/channel/duration/preview-suffix shape.</summary>
    public static MusicCandidate? Parse(string rowContentDescription)
    {
        ArgumentNullException.ThrowIfNull(rowContentDescription);

        var parts = rowContentDescription.Split(", ", StringSplitOptions.None).ToList();
        if (parts.Count < 4)
        {
            return null;
        }

        var last = parts[^1];
        if (!last.Equals("Play a preview", StringComparison.Ordinal) && !last.Equals("Stop the preview", StringComparison.Ordinal))
        {
            return null;
        }

        parts.RemoveAt(parts.Count - 1);

        if (parts.Count > 0 && _shortsUsagePattern.IsMatch(parts[^1]))
        {
            parts.RemoveAt(parts.Count - 1);
        }

        var durationSegments = 0;
        while (durationSegments < MaxDurationSegments
            && parts.Count > 2
            && _durationSegmentPattern.IsMatch(parts[^1]))
        {
            parts.RemoveAt(parts.Count - 1);
            durationSegments++;
        }

        if (durationSegments == 0 || parts.Count < 2)
        {
            return null;
        }

        var channel = parts[^1];
        parts.RemoveAt(parts.Count - 1);
        var title = string.Join(", ", parts);

        return new MusicCandidate(rowContentDescription, title, channel);
    }
}
