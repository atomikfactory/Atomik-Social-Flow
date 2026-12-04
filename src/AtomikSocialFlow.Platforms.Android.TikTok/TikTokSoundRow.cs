namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>
/// Parses one row of TikTok's sound sheet (T4) into a <see cref="MusicCandidate" />. Unlike
/// YouTube's sound-search rows (one content description carrying everything), TikTok exposes the
/// title and the author as two separate <c>TextView</c>s: <c>title</c> (the track title verbatim)
/// and <c>tv_author</c> (<c>"&lt;artist&gt; · ‎&lt;n&gt; posts"</c> — a middle dot U+00B7
/// followed by a left-to-right mark U+200E before the post count). Some rows (an "original sound"
/// attributed only to its creator, e.g. <c>"example_user - original sound"</c>) carry no <c>tv_author</c>
/// at all; <see cref="Parse" /> returns null for those, since there is no artist to match against.
/// </summary>
public static class TikTokSoundRow
{
    private const char AuthorSeparator = '·';
    private const string LeftToRightMark = "‎";

    /// <summary>Parses <paramref name="title" />/<paramref name="authorText" /> into a
    /// <see cref="MusicCandidate" />, or null when either is missing/blank or no artist name remains
    /// once the post-count suffix is removed.</summary>
    public static MusicCandidate? Parse(string? title, string? authorText)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(authorText))
        {
            return null;
        }

        var cleaned = authorText.Replace(LeftToRightMark, string.Empty, StringComparison.Ordinal);
        var separatorIndex = cleaned.IndexOf(AuthorSeparator, StringComparison.Ordinal);
        var artist = (separatorIndex >= 0 ? cleaned[..separatorIndex] : cleaned).Trim();

        return artist.Length == 0 ? null : new MusicCandidate($"{title}, {authorText}", title, artist);
    }
}
