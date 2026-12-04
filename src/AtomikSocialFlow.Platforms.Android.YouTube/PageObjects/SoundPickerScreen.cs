using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The native sound picker: browse (survey step 7), search (steps 8-9) and a tapped result
/// row revealing "Add this music to your video" (step 10).</summary>
internal sealed class SoundPickerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;
    private static readonly TimeSpan _rowPollInterval = TimeSpan.FromMilliseconds(500);

    /// <summary>Taps the search box to open the search layer.</summary>
    public Task<Result> TapSearchFieldAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.SoundSearchField, cancellationToken);

    /// <summary>Types <paramref name="query" /> into the search field and submits it with Enter.</summary>
    public async Task<Result> SearchAsync(string query, CancellationToken cancellationToken)
    {
        var typed = await _ui.TypeIntoAsync(YouTubeSelectors.SoundSearchInput, query, replaceExisting: true, cancellationToken)
            .ConfigureAwait(false);
        return typed.IsFailure ? typed : await _ui.PressKeyAsync(AndroidKey.Enter, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Polls <see cref="GetResultRowsAsync" /> (every 500 ms) until at least one parsable result
    /// row exists or <paramref name="timeout" /> elapses. YouTube renders the (empty) results list before the
    /// rows arrive from the network, so reading rows immediately after the screen is detected finds nothing.
    /// Returns the rows found so far (possibly none) when the timeout elapses; a missing results list counts as
    /// "not loaded yet" rather than a failure while the timeout has not elapsed.</summary>
    public async Task<Result<IReadOnlyList<(UiNode Node, MusicCandidate Candidate)>>> WaitForResultRowsAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        var deadline = _ui.Clock.UtcNow + timeout;
        while (true)
        {
            var rows = await GetResultRowsAsync(cancellationToken).ConfigureAwait(false);
            if (rows.IsSuccess && rows.Value.Count > 0)
            {
                return rows;
            }

            if (_ui.Clock.UtcNow >= deadline)
            {
                return rows.IsSuccess
                    ? rows
                    : Result<IReadOnlyList<(UiNode, MusicCandidate)>>.Success([]);
            }

            await _ui.Clock.DelayAsync(_rowPollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Dumps the current hierarchy and parses every result row inside the results list into
    /// a candidate, keeping the originating node so a selected candidate can be tapped.</summary>
    public async Task<Result<IReadOnlyList<(UiNode Node, MusicCandidate Candidate)>>> GetResultRowsAsync(CancellationToken cancellationToken)
    {
        var resultsList = await _ui.ResolveAsync(YouTubeSelectors.SoundResultsList, cancellationToken).ConfigureAwait(false);
        if (resultsList.IsFailure)
        {
            return Result<IReadOnlyList<(UiNode, MusicCandidate)>>.Failure(resultsList.Error);
        }

        // Each visual row appears twice in the dump: a non-clickable outer container and the clickable inner row
        // carry the same content description (hardware run 2026-09-22 made the matcher report Ambiguous because
        // of the duplicate). Keep one node per description, preferring the clickable one.
        var rows = resultsList.Value.Node.DescendantsAndSelf()
            .Select(node => (Node: node, Candidate: SoundResultRow.Parse(node.ContentDescription)))
            .Where(pair => pair.Candidate is not null)
            .GroupBy(pair => pair.Node.ContentDescription, StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(pair => pair.Node.Clickable).First())
            .Select(pair => (pair.Node, Candidate: pair.Candidate!))
            .ToList();

        return Result<IReadOnlyList<(UiNode, MusicCandidate)>>.Success(rows);
    }

    /// <summary>Taps a result row, then taps "Add this music to your video" within that row. Tapping changes the
    /// row: its description switches from "Play a preview" to "Stop the preview" and the clickable inner row
    /// shrinks to make room for the add button, so the row is re-located by its "title, channel" prefix and the
    /// button is searched inside the row's outer (non-clickable) container.</summary>
    public async Task<Result> SelectRowAsync(UiNode row, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(row);

        var tapRow = await _ui.TapNodeAsync(row, cancellationToken).ConfigureAwait(false);
        if (tapRow.IsFailure)
        {
            return tapRow;
        }

        var refreshed = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        if (refreshed.IsFailure)
        {
            return refreshed.ToResult();
        }

        var parsed = SoundResultRow.Parse(row.ContentDescription);
        var prefix = parsed is null ? row.ContentDescription : $"{parsed.Title}, {parsed.Channel}, ";
        var container = refreshed.Value.AllNodes()
            .Where(n => n.ContentDescription.StartsWith(prefix, StringComparison.Ordinal))
            .OrderBy(n => n.Clickable) // the outer container (not clickable) encloses both the row and the add button
            .ThenByDescending(n => n.Bounds.Width)
            .FirstOrDefault();
        if (container is null)
        {
            return new Error(AutomationErrorCodes.SelectorNotFound, "Could not re-locate the tapped sound result row after tapping it.");
        }

        var addButton = SelectorResolver.Resolve(_ui.Catalog.GetSelector(YouTubeSelectors.SoundAddThisMusic), refreshed.Value, container);
        if (addButton is null)
        {
            return new Error(AutomationErrorCodes.SelectorNotFound, "'Add this music to your video' did not appear within the tapped row.");
        }

        return await _ui.TapNodeAsync(addButton.Node, cancellationToken).ConfigureAwait(false);
    }
}
