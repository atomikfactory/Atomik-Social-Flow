using System.Text.RegularExpressions;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>
/// Resolves a <see cref="SelectorDefinition" /> against a <see cref="UiHierarchy" /> by trying its
/// strategies in order and returning the first hit. Strategies can be scoped to search only inside
/// a given node's subtree (the <c>within</c> parameter of <see cref="Resolve" />), which is how the
/// "Add this music to your video" control is found inside one specific sound search result row.
/// Stateless: every member is static.
/// </summary>
public static class SelectorResolver
{
    /// <summary>Resolves <paramref name="selector" /> against <paramref name="hierarchy" />, optionally
    /// scoped to <paramref name="within" />'s subtree (inclusive of <paramref name="within" /> itself).
    /// Returns null when no strategy matched.</summary>
    public static SelectorResolution? Resolve(SelectorDefinition selector, UiHierarchy hierarchy, UiNode? within = null)
    {
        ArgumentNullException.ThrowIfNull(selector);
        ArgumentNullException.ThrowIfNull(hierarchy);

        var scope = within is null ? hierarchy.AllNodes().ToList() : within.DescendantsAndSelf().ToList();

        foreach (var strategy in selector.Strategies)
        {
            var match = ResolveStrategy(strategy, scope, hierarchy);
            if (match is not null)
            {
                return new SelectorResolution(match, strategy);
            }
        }

        return null;
    }

    private static UiNode? ResolveStrategy(SelectorStrategy strategy, IReadOnlyList<UiNode> scope, UiHierarchy hierarchy)
    {
        if (strategy.NafRowIndex is { } rowIndex && strategy.ContainerResourceId is not null)
        {
            var container = hierarchy.FindByResourceId(strategy.ContainerResourceId);
            if (container is null)
            {
                return null;
            }

            var nafRows = container.DescendantsAndSelf().Where(n => n.NotAccessibilityFriendly).ToList();
            if (rowIndex < 0 || rowIndex >= nafRows.Count)
            {
                return null;
            }

            var candidate = nafRows[rowIndex];
            return strategy.MinHeight is { } minHeight && candidate.Bounds.Height < minHeight ? null : candidate;
        }

        var matches = scope.Where(node => Matches(strategy, node)).ToList();
        var index = strategy.Index ?? 0;
        return index >= 0 && index < matches.Count ? matches[index] : null;
    }

    private static bool Matches(SelectorStrategy strategy, UiNode node)
    {
        if (strategy.ResourceId is not null
            && !string.Equals(node.ResourceId, strategy.ResourceId, StringComparison.Ordinal)
            && !string.Equals(node.ShortResourceId, strategy.ResourceId, StringComparison.Ordinal))
        {
            return false;
        }

        if (strategy.ContentDesc is not null && !string.Equals(node.ContentDescription, strategy.ContentDesc, StringComparison.Ordinal))
        {
            return false;
        }

        if (strategy.ContentDescRegex is not null && !Regex.IsMatch(node.ContentDescription, strategy.ContentDescRegex))
        {
            return false;
        }

        if (strategy.Text is not null && !string.Equals(node.Text, strategy.Text, StringComparison.Ordinal))
        {
            return false;
        }

        if (strategy.TextRegex is not null && !Regex.IsMatch(node.Text, strategy.TextRegex))
        {
            return false;
        }

        if (strategy.ClassName is not null && !string.Equals(node.ClassName, strategy.ClassName, StringComparison.Ordinal))
        {
            return false;
        }

        if (strategy.MinHeight is { } minHeight && node.Bounds.Height < minHeight)
        {
            return false;
        }

        return true;
    }
}
