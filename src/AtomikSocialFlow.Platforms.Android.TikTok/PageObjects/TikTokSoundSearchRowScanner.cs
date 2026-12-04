using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.PageObjects;

/// <summary>One visible row of TikTok's sound-search results (survey T5): the row's own bounds, the
/// text column an <see cref="AtomikSocialFlow.Infrastructure.Adb.Abstractions.IScreenTextRecognizer" />
/// should read (between the cover thumbnail and the "use this sound" checkmark), the checkmark's own
/// bounds (tapped by raw coordinate — it is <c>clickable="false"</c> at every level, T5), and any
/// small icon bounds inside the text column that must be masked before OCR (a note glyph TikTok draws
/// before a currently-playing row's title, which otherwise OCRs as a stray character).</summary>
internal sealed record TikTokSoundSearchRowRegion(UiBounds RowBounds, UiBounds TextColumnBounds, UiBounds CheckBounds, IReadOnlyList<UiBounds> MaskBounds);

/// <summary>
/// Finds every fully-visible result row in the current dump of TikTok's sound-search results screen
/// (<c>ChooseMusicActivity</c>, T5). The rows themselves carry no resource ids (Lynx-rendered) and no
/// text at all, but their bounded boxes ARE in the tree (validated on a real device, 46.9.3): each
/// row is a full-width <c>FrameLayout</c>, direct child of the results <c>RecyclerView</c>, containing
/// a narrower "cover" box near the left edge and a narrower "checkmark" box near the right edge — each
/// row's own inner icons (the cover's placeholder image, the checkmark glyph) sit well clear of their
/// box's own edge proximity to the row (see <see cref="EdgeProximity" />), which is what tells the two
/// boxes apart from their own children without any resource id (deliberately not id-based, matching
/// T-Q5's "TikTok's obfuscated ids break every release" policy). The very first such <c>FrameLayout</c>
/// is always the "Videos with related sounds"
/// horizontal carousel, distinguished from a real result row by containing a nested
/// <c>RecyclerView</c> descendant (the carousel's own scroller) — real rows never do. A row whose
/// bottom edge dips below the "Current sound" bar's top edge (found via
/// <c>soundSearch.currentSoundName</c>'s clickable ancestor, the bar itself) is excluded: it sits
/// behind that sticky overlay and is not actually visible to be read or tapped.
/// </summary>
internal static class TikTokSoundSearchRowScanner
{
    private const string CurrentSoundNameResourceId = "tv_music_select_name";

    /// <summary>Distance (px) from a row's edge within which a child box still counts as "near" that
    /// edge (cover near the left, checkmark near the right) — wide enough for the recorded fixture's
    /// ~40 px margins, narrow enough to never mistake the row's own full-width wrapper layers for
    /// either box (those are excluded up front by width, see <see cref="TryBuildRegion" />).</summary>
    private const int EdgeProximity = 60;

    /// <summary>Padding (px) kept clear on each side of the text column, between the cover/checkmark
    /// boxes and where OCR actually starts reading — mirrors the validated crop (cropping starting
    /// exactly at the text's first pixel clips the first letter).</summary>
    private const int TextColumnPadding = 8;

    /// <summary>Scans <paramref name="hierarchy" /> for every fully-visible result row.</summary>
    public static IReadOnlyList<TikTokSoundSearchRowRegion> ScanVisibleRows(UiHierarchy hierarchy)
    {
        ArgumentNullException.ThrowIfNull(hierarchy);

        var currentSoundBarTop = hierarchy.FindByResourceId(CurrentSoundNameResourceId)?.ClickableSelfOrAncestor()?.Bounds.Top;

        var regions = new List<TikTokSoundSearchRowRegion>();
        foreach (var row in FindRowContainers(hierarchy))
        {
            if (currentSoundBarTop is { } barTop && row.Bounds.Bottom > barTop)
            {
                continue; // covered by the "Current sound" bar; not actually visible.
            }

            if (TryBuildRegion(row) is { } region)
            {
                regions.Add(region);
            }
        }

        return regions;
    }

    /// <summary>The results <c>RecyclerView</c>'s direct children, excluding the leading "related
    /// sounds" carousel (identified by containing a nested <c>RecyclerView</c> — real rows never do).</summary>
    private static IEnumerable<UiNode> FindRowContainers(UiHierarchy hierarchy)
    {
        var resultsList = hierarchy.AllNodes()
            .Where(n => n.ClassName == "androidx.recyclerview.widget.RecyclerView")
            .FirstOrDefault(n => n.Children.Count > 0 && n.Children.All(c => c.ClassName == "android.widget.FrameLayout"));
        if (resultsList is null)
        {
            yield break;
        }

        foreach (var child in resultsList.Children)
        {
            if (!child.DescendantsAndSelf().Any(d => d.ClassName == "androidx.recyclerview.widget.RecyclerView"))
            {
                yield return child;
            }
        }
    }

    /// <summary>Locates <paramref name="row" />'s cover and checkmark boxes and derives the text
    /// column and mask rectangles from them; null when the row's shape does not match (defensive —
    /// every recorded row does).</summary>
    private static TikTokSoundSearchRowRegion? TryBuildRegion(UiNode row)
    {
        // Full-row-width wrapper layers (several, one per nesting level) are excluded by width so only
        // the two genuinely narrower boxes (cover, checkmark) remain as candidates.
        var partial = row.DescendantsAndSelf()
            .Where(n => n.Bounds != row.Bounds && n.Bounds.Width > 0 && n.Bounds.Width < row.Bounds.Width / 2)
            .ToList();

        var cover = partial
            .Where(n => n.Bounds.Left - row.Bounds.Left <= EdgeProximity)
            .OrderByDescending(n => n.Bounds.Width)
            .FirstOrDefault();
        var check = partial
            .Where(n => row.Bounds.Right - n.Bounds.Right <= EdgeProximity)
            .OrderByDescending(n => n.Bounds.Width)
            .FirstOrDefault();

        if (cover is null || check is null || cover.Bounds.Right >= check.Bounds.Left)
        {
            return null;
        }

        var textColumn = new UiBounds(cover.Bounds.Right + TextColumnPadding, row.Bounds.Top, check.Bounds.Left - TextColumnPadding, row.Bounds.Bottom);
        var masks = row.DescendantsAndSelf()
            .Where(n => n.ClassName == "android.widget.ImageView" && n.Bounds.Left >= textColumn.Left && n.Bounds.Right <= textColumn.Right)
            .Select(n => n.Bounds)
            .ToList();

        return new TikTokSoundSearchRowRegion(row.Bounds, textColumn, check.Bounds, masks);
    }
}
