namespace AtomikSocialFlow.Domain;

/// <summary>The catalog track chosen for a short, the mode it was chosen in, and the search
/// query used against the platform's native music picker.</summary>
public sealed record MusicSelection
{
    private MusicSelection(MusicTrack track, MusicSelectionMode mode, string query)
    {
        Track = track;
        Mode = mode;
        Query = query;
    }

    /// <summary>The selected catalog track.</summary>
    public MusicTrack Track { get; }

    /// <summary>Whether the selection was automatic or manually assisted.</summary>
    public MusicSelectionMode Mode { get; }

    /// <summary>The search query submitted to the platform's music picker.</summary>
    public string Query { get; }

    /// <summary>Creates a selection. When <paramref name="query" /> is omitted, it defaults to "Artist Title".</summary>
    public static MusicSelection Create(MusicTrack track, MusicSelectionMode mode, string? query = null)
    {
        ArgumentNullException.ThrowIfNull(track);
        return new MusicSelection(track, mode, query ?? $"{track.Artist} {track.Title}");
    }
}
