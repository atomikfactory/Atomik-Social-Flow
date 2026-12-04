using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>One row of the currently visible sound-sheet tab: the underlying node (tapped to
/// select/deselect it), the parsed candidate, and whether the row already shows the "selected" icons
/// (<c>Cut</c> / <c>Add to Favorites</c>, T4/T6).</summary>
internal sealed record TikTokSoundSheetRow(UiNode Node, MusicCandidate Candidate, bool IsSelected)
{
    /// <summary>A selected row's two action icons ("Cut" / "Add to Favorites") sit clear of the
    /// row's own cover thumbnail and title/author text; no unselected row carries any clickable
    /// <c>ImageView</c> at all (validated against every recorded 46.9.3/47.1.3 fixture row), so two or
    /// more is an unambiguous "selected" signal even without their content description.</summary>
    private const int SelectionIconCount = 2;

    /// <summary>Finds every parsable row (<c>vertical_item_music_new_rl</c>) in the current dump.
    /// A row without a <c>tv_author</c> (an "original sound" attributed only to its creator) does not
    /// parse (<see cref="TikTokSoundRow.Parse" />) and is skipped — it has no artist to match against.
    /// Scans the whole hierarchy rather than a single tab's own container, since the sheet's
    /// <c>ViewPager</c> exposes no separate stable container per tab (a known simplification: if a
    /// future TikTok build keeps an adjacent tab's rows attached off-screen, this would need to scope
    /// to the active tab's page instead).</summary>
    public static IReadOnlyList<TikTokSoundSheetRow> ScanAll(UiHierarchy hierarchy)
    {
        ArgumentNullException.ThrowIfNull(hierarchy);

        var rows = new List<TikTokSoundSheetRow>();
        foreach (var rowNode in hierarchy.AllNodes().Where(n => n.ShortResourceId == "vertical_item_music_new_rl"))
        {
            var descendants = rowNode.DescendantsAndSelf().ToList();
            var title = descendants.FirstOrDefault(n => n.ShortResourceId == "title")?.Text;
            var author = descendants.FirstOrDefault(n => n.ShortResourceId == "tv_author")?.Text;
            var candidate = TikTokSoundRow.Parse(title, author);
            if (candidate is null)
            {
                continue;
            }

            rows.Add(new TikTokSoundSheetRow(rowNode, candidate, IsRowSelected(descendants)));
        }

        return rows;
    }

    /// <summary>True when <paramref name="descendants" /> (a row and everything under it) shows the
    /// "selected" action icons. 46.9.3 exposed them as content-desc "Cut"/"Add to Favorites"; TikTok
    /// 47.1.3 dropped both descriptions (the same regression as the sound sheet's own Search icon,
    /// M1) but kept the icons themselves as the row's only clickable <c>ImageView</c>s, so a
    /// description-free structural fallback (two or more clickable, undescribed
    /// <c>ImageView</c>s) still finds them on either version.</summary>
    private static bool IsRowSelected(IReadOnlyList<UiNode> descendants)
    {
        if (descendants.Any(n => n.ContentDescription is "Cut" or "Add to Favorites"))
        {
            return true;
        }

        var undescribedClickableImages = descendants.Count(n =>
            n.ClassName == "android.widget.ImageView" && n.Clickable && n.ContentDescription.Length == 0);
        return undescribedClickableImages >= SelectionIconCount;
    }
}
