using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>TikTok's sound sheet (T4, T6): tabs Hot / For You / Favorites / Recent, each a page of
/// rows; a bottom bar Original / Sound / Volume. The "search" tab is deliberately not exposed here —
/// its results are not in the accessibility tree at all (T5) — so nothing in this class ever opens it.</summary>
internal sealed class SoundSheetScreen(UiDriver ui, ILogger? logger = null)
{
    /// <summary>The sheet's own tabs, in physical left-to-right order (M1: used only to derive the
    /// tab row's vertical band and its rightmost edge for <see cref="TapSearchAsync" />'s id-free
    /// fallback — never to pick which tab to open).</summary>
    private static readonly IReadOnlyList<string> _tabSelectorNames =
    [
        TikTokSelectors.SoundTabHot,
        TikTokSelectors.SoundTabForYou,
        TikTokSelectors.SoundTabFavorites,
        TikTokSelectors.SoundTabRecent,
    ];

    private readonly UiDriver _ui = ui;
    private readonly ILogger? _logger = logger;

    /// <summary>Taps the tab named by <paramref name="tabSelectorName" /> (one of
    /// <see cref="TikTokSelectors.SoundTabFavorites" />/<see cref="TikTokSelectors.SoundTabRecent" />/
    /// <see cref="TikTokSelectors.SoundTabForYou" />).</summary>
    public Task<Result> TapTabAsync(string tabSelectorName, CancellationToken cancellationToken) =>
        _ui.TapAsync(tabSelectorName, cancellationToken);

    /// <summary>Dumps the current hierarchy and parses every row of whichever tab is currently showing.</summary>
    public async Task<Result<IReadOnlyList<TikTokSoundSheetRow>>> ReadRowsAsync(CancellationToken cancellationToken)
    {
        var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        return dump.IsFailure
            ? Result<IReadOnlyList<TikTokSoundSheetRow>>.Failure(dump.Error)
            : Result<IReadOnlyList<TikTokSoundSheetRow>>.Success(TikTokSoundSheetRow.ScanAll(dump.Value));
    }

    /// <summary>Taps a row (selecting it if unselected, or deselecting it if it was the one already
    /// selected, T6 — tapping toggles).</summary>
    public Task<Result> TapRowAsync(UiNode row, CancellationToken cancellationToken) =>
        _ui.TapNodeAsync(row, cancellationToken);

    /// <summary>Taps "Volume" to open the volume sheet.</summary>
    public Task<Result> TapVolumeAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(TikTokSelectors.SoundVolumeButton, cancellationToken);

    /// <summary>Taps the sheet's own Search icon (T5), opening <c>ChooseMusicActivity</c>
    /// (<see cref="TikTokSelectors.Screens.SoundSearch" />) — only reached by the OCR search fallback
    /// once Favorites/Recent/For You found no confident match. Tries <c>contentDesc=Search</c> first
    /// (46.9.3); TikTok 47.1.3 dropped that description from the icon (M1: same resource id every
    /// release, no text, no content-desc) but kept its position — the only clickable
    /// <c>ImageView</c> whose vertical centre sits inside the tab row (Hot/For You/Favorites/Recent)
    /// and to the right of the rightmost tab — so a failed resolve falls back to that id-free,
    /// description-free heuristic instead of giving up. Never taps outside that band.</summary>
    public async Task<Result> TapSearchAsync(CancellationToken cancellationToken)
    {
        var tap = await _ui.TapAsync(TikTokSelectors.SoundSearchButton, cancellationToken).ConfigureAwait(false);
        if (tap.IsSuccess)
        {
            return tap;
        }

        var fallback = await TryTapSearchByTabRowPositionAsync(cancellationToken).ConfigureAwait(false);
        return fallback ?? tap;
    }

    /// <summary>M1's id-free fallback for <see cref="TapSearchAsync" />: returns null (never a
    /// failure of its own) when no tab resolves or no candidate icon is found in the expected band,
    /// so the caller reports the original <c>sound.searchButton</c> resolution error instead.</summary>
    private async Task<Result?> TryTapSearchByTabRowPositionAsync(CancellationToken cancellationToken)
    {
        var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return null;
        }

        var tabs = _tabSelectorNames
            .Select(name => SelectorResolver.Resolve(_ui.Catalog.GetSelector(name), dump.Value)?.Node)
            .Where(node => node is not null)
            .Select(node => node!)
            .ToList();
        if (tabs.Count == 0)
        {
            return null;
        }

        var bandTop = tabs.Min(t => t.Bounds.Top);
        var bandBottom = tabs.Max(t => t.Bounds.Bottom);
        var rightmostTabRight = tabs.Max(t => t.Bounds.Right);

        var candidate = dump.Value.AllNodes()
            .Where(n => n.ClassName == "android.widget.ImageView" && n.Clickable)
            .Where(n => n.Bounds.Left >= rightmostTabRight)
            .Where(n => n.Bounds.Center.Y >= bandTop && n.Bounds.Center.Y <= bandBottom)
            .OrderBy(n => n.Bounds.Left)
            .FirstOrDefault();
        if (candidate is null)
        {
            return null;
        }

        if (_logger?.IsEnabled(LogLevel.Debug) == true)
        {
            _logger.LogDebug(
                "TapSearchAsync: '{Selector}' did not resolve by content description; matched the id-free "
                    + "tab-row fallback at {Bounds}.",
                TikTokSelectors.SoundSearchButton,
                candidate.Bounds);
        }

        return await _ui.TapNodeAsync(candidate, cancellationToken).ConfigureAwait(false);
    }
}
