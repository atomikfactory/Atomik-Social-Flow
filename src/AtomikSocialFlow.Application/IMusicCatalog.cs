using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>CRUD and search over the local music catalog.</summary>
public interface IMusicCatalog
{
    /// <summary>All catalog tracks.</summary>
    Task<Result<IReadOnlyList<MusicTrack>>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>A single track by id.</summary>
    Task<Result<MusicTrack>> GetAsync(string trackId, CancellationToken cancellationToken);

    /// <summary>Adds <paramref name="track" /> to the catalog.</summary>
    Task<Result<MusicTrack>> AddAsync(MusicTrack track, CancellationToken cancellationToken);

    /// <summary>Removes the track with id <paramref name="trackId" />.</summary>
    Task<Result> RemoveAsync(string trackId, CancellationToken cancellationToken);

    /// <summary>Tracks whose artist, title, or aliases contain <paramref name="query" /> (case-insensitive).</summary>
    Task<Result<IReadOnlyList<MusicTrack>>> SearchAsync(string query, CancellationToken cancellationToken);
}
