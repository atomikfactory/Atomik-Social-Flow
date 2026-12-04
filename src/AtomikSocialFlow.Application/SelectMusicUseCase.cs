using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Looks up a catalog track and builds a <see cref="MusicSelection" /> from it.</summary>
public sealed class SelectMusicUseCase(IMusicCatalog catalog)
{
    private readonly IMusicCatalog _catalog = catalog;

    /// <summary>Builds a selection for the track with <paramref name="trackId" />.</summary>
    public async Task<Result<MusicSelection>> ExecuteAsync(string trackId, MusicSelectionMode mode, CancellationToken cancellationToken)
    {
        var trackResult = await _catalog.GetAsync(trackId, cancellationToken).ConfigureAwait(false);
        return trackResult.IsFailure ? trackResult.Error : MusicSelection.Create(trackResult.Value, mode);
    }
}
