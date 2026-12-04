using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>
/// Recognition rules for one screen: an optional activity-name pattern, selectors that must all be
/// present, selectors where any one being present adds confidence, and selectors that must be
/// <em>absent</em> for the screen to match. <see cref="LayerRootResourceId" /> is set when the
/// dump can contain this screen stacked under another (survey S4, e.g. the sound picker's
/// <c>music_search_root</c> or <c>reel_pivot_root_view</c>) — detection looks only within the
/// currently-active layer's subtree for such a screen. Which layer counts as "active" when several
/// known layer roots are present in the same dump (survey S4 observed the browse layer's node
/// appearing *after* the search layer's in dump order in some captures, so document order alone is
/// not a reliable z-order signal) is decided by <see cref="LayerPriority" />: the present layer root
/// declared with the highest priority by any screen wins; dump order is only a tiebreaker.
/// </summary>
public sealed record ScreenDefinition(
    string Name,
    string? ActivityRegex,
    IReadOnlyList<string> RequiredSelectors,
    IReadOnlyList<string> AnySelectors,
    IReadOnlyList<string>? ForbiddenSelectors,
    WorkflowState? CorrespondingState,
    string? LayerRootResourceId,
    int LayerPriority = 0);
