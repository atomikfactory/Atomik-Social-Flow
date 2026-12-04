using System.Text.RegularExpressions;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>
/// Identifies which catalog screen a dumped hierarchy shows. Confidence is weighted: activity match
/// contributes 0.4, all required selectors present contributes 0.5, and the fraction of any-selectors
/// present contributes up to 0.1 (docs/plan/03-domain-and-interfaces.md). A screen scores 0 outright
/// when a required selector is missing, a forbidden-for-this-screen selector is present, or (survey
/// S4) the screen belongs to a different stacked layer than the one currently on top.
/// </summary>
public static class ScreenDetector
{
    private const double RequiredSatisfiedWeight = 0.5;
    private const double ActivityMatchWeight = 0.4;
    private const double AnySelectorsWeight = 0.1;

    /// <summary>Detects the best-matching screen, or a <c>Name = "Unknown"</c>, zero-confidence,
    /// <c>null</c>-state result when nothing scores above 0.</summary>
    public static PlatformScreen Detect(SelectorCatalog catalog, UiHierarchy hierarchy, string activity)
    {
        var all = DetectAll(catalog, hierarchy, activity);
        var best = all.Count == 0 ? null : all.MaxBy(s => s.Confidence);
        return best is { Confidence: > 0 } ? best : new PlatformScreen("Unknown", 0, null);
    }

    /// <summary>Scores every screen in the catalog against the same hierarchy/activity (sharing the
    /// same "which stacked layer is on top" computation every screen is judged against). Useful for
    /// diagnostics and for asserting, in tests, that only the expected screen scores highly.</summary>
    public static IReadOnlyList<PlatformScreen> DetectAll(SelectorCatalog catalog, UiHierarchy hierarchy, string activity)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(hierarchy);
        ArgumentNullException.ThrowIfNull(activity);

        var (activeLayerId, activeLayerNode) = FindActiveLayer(catalog, hierarchy);

        return catalog.Screens.Values
            .Select(screen => new PlatformScreen(
                screen.Name, Score(catalog, screen, hierarchy, activity, activeLayerId, activeLayerNode), screen.CorrespondingState))
            .ToList();
    }

    private static (string? LayerId, UiNode? LayerNode) FindActiveLayer(SelectorCatalog catalog, UiHierarchy hierarchy)
    {
        // A layer root's priority is the highest priority declared by any screen that uses it.
        var priorityByLayerId = catalog.Screens.Values
            .Where(s => s.LayerRootResourceId is not null)
            .GroupBy(s => s.LayerRootResourceId!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Max(s => s.LayerPriority), StringComparer.Ordinal);

        if (priorityByLayerId.Count == 0)
        {
            return (null, null);
        }

        // Among every occurrence of a known layer root actually present in this dump, the active one is
        // whichever has the highest declared priority; dump order only breaks ties (survey S4: document
        // order is not a reliable z-order signal across every screen combination).
        string? bestId = null;
        UiNode? bestNode = null;
        var bestPriority = int.MinValue;
        foreach (var node in hierarchy.AllNodes())
        {
            if (!priorityByLayerId.TryGetValue(node.ShortResourceId, out var priority))
            {
                continue;
            }

            if (priority >= bestPriority)
            {
                bestPriority = priority;
                bestId = node.ShortResourceId;
                bestNode = node;
            }
        }

        return (bestId, bestNode);
    }

    private static double Score(
        SelectorCatalog catalog,
        ScreenDefinition screen,
        UiHierarchy hierarchy,
        string activity,
        string? activeLayerId,
        UiNode? activeLayerNode)
    {
        if (screen.LayerRootResourceId is not null)
        {
            if (!string.Equals(screen.LayerRootResourceId, activeLayerId, StringComparison.Ordinal))
            {
                return 0;
            }
        }
        else if (activeLayerId is not null)
        {
            // Some other screen's overlay layer is currently on top of this (layer-less) screen.
            return 0;
        }

        var scope = screen.LayerRootResourceId is not null ? activeLayerNode : null;

        if (screen.ForbiddenSelectors is { Count: > 0 } forbidden
            && forbidden.Any(name => SelectorResolver.Resolve(catalog.GetSelector(name), hierarchy, scope) is not null))
        {
            return 0;
        }

        if (screen.RequiredSelectors.Any(name => SelectorResolver.Resolve(catalog.GetSelector(name), hierarchy, scope) is null))
        {
            return 0;
        }

        var confidence = RequiredSatisfiedWeight;

        if (screen.ActivityRegex is null || Regex.IsMatch(activity, screen.ActivityRegex))
        {
            confidence += ActivityMatchWeight;
        }

        if (screen.AnySelectors.Count == 0)
        {
            confidence += AnySelectorsWeight;
        }
        else
        {
            var matched = screen.AnySelectors.Count(name => SelectorResolver.Resolve(catalog.GetSelector(name), hierarchy, scope) is not null);
            confidence += AnySelectorsWeight * matched / screen.AnySelectors.Count;
        }

        return confidence;
    }
}
