namespace AtomikSocialFlow.Domain;

/// <summary>A catalog entry identified by <see cref="TrackId" />: an artist/title pair with
/// extensible platform references, aliases, and free-form notes. Equality is by identity
/// (<see cref="TrackId" />), since this is a catalog entity, not a pure value.</summary>
public sealed class MusicTrack : IEquatable<MusicTrack>
{
    /// <summary>Creates a catalog track. <paramref name="artist" /> and <paramref name="title" /> must be non-blank.</summary>
    public MusicTrack(
        string trackId,
        string artist,
        string title,
        IReadOnlyDictionary<Platform, PlatformTrackReference>? platformReferences = null,
        IReadOnlyList<string>? aliases = null,
        string? album = null,
        string? notes = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artist);
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentNullException.ThrowIfNull(trackId);

        TrackId = trackId;
        Artist = artist;
        Title = title;
        PlatformReferences = platformReferences ?? new Dictionary<Platform, PlatformTrackReference>();
        Aliases = aliases ?? Array.Empty<string>();
        Album = album;
        Notes = notes;
    }

    /// <summary>The catalog identifier, stable across edits.</summary>
    public string TrackId { get; }

    /// <summary>The track's artist.</summary>
    public string Artist { get; }

    /// <summary>The track's title.</summary>
    public string Title { get; }

    /// <summary>Per-platform native ids/URLs for exact-match selection, keyed by platform.</summary>
    public IReadOnlyDictionary<Platform, PlatformTrackReference> PlatformReferences { get; }

    /// <summary>Alternate spellings/titles used to help matching.</summary>
    public IReadOnlyList<string> Aliases { get; }

    /// <summary>Optional album name.</summary>
    public string? Album { get; }

    /// <summary>Optional free-form notes.</summary>
    public string? Notes { get; }

    /// <summary>"Artist - Title", used in UI dropdowns and manual-action instructions.</summary>
    public string DisplayName => $"{Artist} - {Title}";

    /// <summary>Returns a new track with <paramref name="reference" /> added/replaced for <paramref name="platform" />.</summary>
    public MusicTrack WithPlatformReference(Platform platform, PlatformTrackReference reference)
    {
        var merged = new Dictionary<Platform, PlatformTrackReference>(PlatformReferences) { [platform] = reference };
        return new MusicTrack(TrackId, Artist, Title, merged, Aliases, Album, Notes);
    }

    /// <inheritdoc />
    public bool Equals(MusicTrack? other) => other is not null && string.Equals(TrackId, other.TrackId, StringComparison.Ordinal);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as MusicTrack);

    /// <inheritdoc />
    public override int GetHashCode() => TrackId.GetHashCode(StringComparison.Ordinal);
}
