using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.PageObjects;

/// <summary>The audio browser and its search results (docs/plan/09-tiktok-instagram.md I2-I3): one
/// bottom sheet whose content is replaced as the user types (no separate "open search" step, unlike
/// YouTube). Typing filters live; no Enter is needed.</summary>
internal sealed class AudioPickerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;
    private static readonly TimeSpan _rowPollInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>Types <paramref name="query" /> into the search field, replacing any existing text.
    /// The results list re-renders live; no key press is submitted.</summary>
    public Task<Result> SearchAsync(string query, CancellationToken cancellationToken) =>
        _ui.TypeIntoAsync(InstagramSelectors.AudioRowSearchEditText, query, replaceExisting: true, cancellationToken);

    /// <summary>Polls <paramref name="containerSelectorName" /> (<see cref="InstagramSelectors.AudioSearchResultsContainer" />
    /// for search results) until at least one parsable row exists or <paramref name="timeout" />
    /// elapses, mirroring YouTube's sound picker (results can render before rows arrive).</summary>
    public async Task<Result<IReadOnlyList<(UiNode Node, MusicCandidate Candidate)>>> WaitForResultRowsAsync(
        string containerSelectorName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = _ui.Clock.UtcNow + timeout;
        while (true)
        {
            var rows = await GetResultRowsAsync(containerSelectorName, cancellationToken).ConfigureAwait(false);
            if (rows.IsSuccess && rows.Value.Count > 0)
            {
                return rows;
            }

            if (_ui.Clock.UtcNow >= deadline)
            {
                return rows.IsSuccess ? rows : Result<IReadOnlyList<(UiNode, MusicCandidate)>>.Success([]);
            }

            await _ui.Clock.DelayAsync(_rowPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Dumps the current hierarchy and parses every descendant of the results container
    /// whose content description matches <see cref="InstagramTrackRow.Parse" />.</summary>
    public async Task<Result<IReadOnlyList<(UiNode Node, MusicCandidate Candidate)>>> GetResultRowsAsync(
        string containerSelectorName, CancellationToken cancellationToken)
    {
        var container = await _ui.ResolveAsync(containerSelectorName, cancellationToken).ConfigureAwait(false);
        if (container.IsFailure)
        {
            return Result<IReadOnlyList<(UiNode, MusicCandidate)>>.Failure(container.Error);
        }

        var rows = container.Value.Node.DescendantsAndSelf()
            .Select(node => (Node: node, Candidate: InstagramTrackRow.Parse(node.ContentDescription)))
            .Where(pair => pair.Candidate is not null)
            .Select(pair => (pair.Node, Candidate: pair.Candidate!))
            .ToList();

        return Result<IReadOnlyList<(UiNode, MusicCandidate)>>.Success(rows);
    }

    /// <summary>Taps a result row, which previews it and reveals the <c>audio_bar</c> footer.</summary>
    public Task<Result> TapRowAsync(UiNode row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);
        return _ui.TapNodeAsync(row, cancellationToken);
    }

    /// <summary>Reads the preview bar's "Select track &lt;title&gt; by &lt;artist&gt;" tap target
    /// (its content description, not its text, carries the label), used to confirm the tapped row
    /// is the one now previewing before tapping it to open the trimmer.</summary>
    public async Task<Result<string>> ReadPreviewBarSelectTapTargetAsync(CancellationToken cancellationToken)
    {
        var resolved = await _ui.ResolveAsync(InstagramSelectors.AudioPreviewBarSelectTapTarget, cancellationToken).ConfigureAwait(false);
        return resolved.IsFailure ? Result<string>.Failure(resolved.Error) : resolved.Value.Node.ContentDescription;
    }

    /// <summary>Taps the preview bar's "Select track" arrow to open the trimmer.</summary>
    public Task<Result> TapPreviewBarSelectTapTargetAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(InstagramSelectors.AudioPreviewBarSelectTapTarget, cancellationToken);
}
