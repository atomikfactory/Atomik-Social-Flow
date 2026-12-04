using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An in-memory <see cref="IMusicCatalog" />.</summary>
public sealed class FakeMusicCatalog : IMusicCatalog
{
    private readonly Dictionary<string, MusicTrack> _tracks = new(StringComparer.Ordinal);

    /// <summary>Seeds the catalog with <paramref name="track" />.</summary>
    public void Seed(MusicTrack track) => _tracks[track.TrackId] = track;

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<MusicTrack>>> GetAllAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<IReadOnlyList<MusicTrack>>.Success(_tracks.Values.ToList()));

    /// <inheritdoc />
    public Task<Result<MusicTrack>> GetAsync(string trackId, CancellationToken cancellationToken) =>
        Task.FromResult(_tracks.TryGetValue(trackId, out var track)
            ? Result<MusicTrack>.Success(track)
            : Result<MusicTrack>.Failure(new Error("Catalog.NotFound", $"No track with id '{trackId}'.")));

    /// <inheritdoc />
    public Task<Result<MusicTrack>> AddAsync(MusicTrack track, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(track);
        _tracks[track.TrackId] = track;
        return Task.FromResult(Result<MusicTrack>.Success(track));
    }

    /// <inheritdoc />
    public Task<Result> RemoveAsync(string trackId, CancellationToken cancellationToken)
    {
        _tracks.Remove(trackId);
        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<MusicTrack>>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var matches = _tracks.Values
            .Where(t => t.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                || t.Aliases.Any(a => a.Contains(query, StringComparison.OrdinalIgnoreCase)))
            .ToList();
        return Task.FromResult(Result<IReadOnlyList<MusicTrack>>.Success(matches));
    }
}
