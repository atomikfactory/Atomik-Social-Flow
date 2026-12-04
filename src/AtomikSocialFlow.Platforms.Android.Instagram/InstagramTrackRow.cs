namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>
/// Parses one Instagram audio-picker row's accessibility content description
/// (docs/plan/09-tiktok-instagram.md I2): the audio browser's rows read
/// <c>"Select track &lt;title&gt; by &lt;artist&gt;,&lt;n reel(s)&gt;,&lt;m:ss&gt;"</c>, the search
/// results' rows read <c>"Select track &lt;title&gt; by &lt;artist&gt;,&lt;m:ss&gt;"</c> or
/// <c>"...,explicit,&lt;m:ss&gt;"</c>, and the preview bar's "Select track" button
/// (<c>audio_bar_select_tap_target</c>) reads just <c>"Select track &lt;title&gt; by &lt;artist&gt;"</c>
/// with no trailing segments at all. Parsing works from a fixed prefix and the *last* <c>" by "</c>
/// separator (a title could itself contain " by "), then takes everything up to the first comma (or
/// to the end, for the preview-bar shape) as the artist.
/// </summary>
public static class InstagramTrackRow
{
    private const string SelectTrackPrefix = "Select track ";
    private const string BySeparator = " by ";

    /// <summary>Parses <paramref name="rowContentDescription" /> into a <see cref="MusicCandidate" />,
    /// or null when it does not have the <c>"Select track &lt;title&gt; by &lt;artist&gt;..."</c> shape.</summary>
    public static MusicCandidate? Parse(string rowContentDescription)
    {
        ArgumentNullException.ThrowIfNull(rowContentDescription);

        if (!rowContentDescription.StartsWith(SelectTrackPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var rest = rowContentDescription[SelectTrackPrefix.Length..];
        var byIndex = rest.LastIndexOf(BySeparator, StringComparison.Ordinal);
        if (byIndex < 0)
        {
            return null;
        }

        var title = rest[..byIndex];
        var afterBy = rest[(byIndex + BySeparator.Length)..];
        var commaIndex = afterBy.IndexOf(',', StringComparison.Ordinal);
        var artist = commaIndex < 0 ? afterBy : afterBy[..commaIndex];

        return title.Length == 0 || artist.Length == 0
            ? null
            : new MusicCandidate(rowContentDescription, title, artist);
    }
}
