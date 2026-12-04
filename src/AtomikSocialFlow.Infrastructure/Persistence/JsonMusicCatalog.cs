using System.Globalization;
using System.Text;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>The persisted shape of the catalog file: just the track list.</summary>
internal sealed record CatalogData(IReadOnlyList<MusicTrack> Tracks);

/// <summary>A <see cref="IMusicCatalog" /> backed by a single JSON file (<c>catalog.json</c>).
/// When the file does not exist yet, <see cref="DefaultCatalog.Seed" /> is used.</summary>
public sealed class JsonMusicCatalog : IMusicCatalog, IDisposable
{
    private readonly JsonFileStore<CatalogData> _store;
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Creates a catalog backed by <paramref name="filePath" />.</summary>
    public JsonMusicCatalog(string filePath, IClock clock, ILogger<JsonMusicCatalog> logger)
    {
        _store = new JsonFileStore<CatalogData>(filePath, clock, logger, new JsonFileStoreOptions<CatalogData>
        {
            CurrentSchemaVersion = 1,
            DefaultFactory = () => new CatalogData(DefaultCatalog.Seed),
        });
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<MusicTrack>>> GetAllAsync(CancellationToken cancellationToken)
    {
        var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<MusicTrack>>.Success(Ordered(data.Tracks));
    }

    /// <inheritdoc />
    public async Task<Result<MusicTrack>> GetAsync(string trackId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trackId);

        var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var track = data.Tracks.FirstOrDefault(t => string.Equals(t.TrackId, trackId, StringComparison.Ordinal));
        return track is null
            ? new Error("Catalog.TrackNotFound", $"No track with id '{trackId}'.")
            : Result<MusicTrack>.Success(track);
    }

    /// <inheritdoc />
    public async Task<Result<MusicTrack>> AddAsync(MusicTrack track, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(track);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            if (data.Tracks.Any(t => string.Equals(t.TrackId, track.TrackId, StringComparison.Ordinal)))
            {
                return new Error("Catalog.DuplicateTrackId", $"A track with id '{track.TrackId}' already exists.");
            }

            var updated = new CatalogData([.. data.Tracks, track]);
            await _store.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
            return Result<MusicTrack>.Success(track);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Result> RemoveAsync(string trackId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(trackId);

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
            var remaining = data.Tracks.Where(t => !string.Equals(t.TrackId, trackId, StringComparison.Ordinal)).ToList();
            if (remaining.Count == data.Tracks.Count)
            {
                return new Error("Catalog.TrackNotFound", $"No track with id '{trackId}'.");
            }

            await _store.SaveAsync(new CatalogData(remaining), cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<MusicTrack>>> SearchAsync(string query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var terms = Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (terms.Length == 0)
        {
            return Result<IReadOnlyList<MusicTrack>>.Success(Ordered(data.Tracks));
        }

        var matches = data.Tracks.Where(track =>
        {
            var haystack = Fold($"{track.Artist} {track.Title} {string.Join(' ', track.Aliases)}");
            return terms.All(term => haystack.Contains(term, StringComparison.Ordinal));
        });

        return Result<IReadOnlyList<MusicTrack>>.Success(Ordered(matches));
    }

    private static List<MusicTrack> Ordered(IEnumerable<MusicTrack> tracks) =>
        tracks
            .OrderBy(t => t.Artist, StringComparer.Ordinal)
            .ThenBy(t => t.Title, StringComparer.Ordinal)
            .ToList();

    /// <summary>Case- and diacritics-folds <paramref name="value" /> for comparison: Unicode
    /// decomposes accented letters, non-spacing marks are stripped, and the result is upper-invariant.</summary>
    private static string Fold(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(ch);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC).ToUpperInvariant();
    }
}
