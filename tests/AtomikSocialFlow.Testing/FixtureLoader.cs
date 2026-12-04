using System.Globalization;
using System.Xml.Linq;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Testing;

/// <summary>
/// Parses a recorded <c>uiautomator dump</c> XML file (as saved under <c>tests/Fixtures</c>) into a
/// <see cref="UiHierarchy" />. This is a test-only stand-in for the real parser A2 ships in
/// <c>AtomikSocialFlow.Infrastructure.Adb</c>; it is deliberately minimal (no schema validation, no
/// tolerance for malformed input beyond what the fixtures need).
/// </summary>
public static class FixtureLoader
{
    private const string DumpedToSuffix = "UI hierchary dumped to: /dev/tty";

    /// <summary>Reads and parses the <c>hierarchy.xml</c> fixture at <paramref name="path" />.</summary>
    public static UiHierarchy LoadHierarchy(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return ParseHierarchy(File.ReadAllText(path));
    }

    /// <summary>Parses raw <c>uiautomator dump</c> XML (with an optional trailing "UI hierchary dumped
    /// to: /dev/tty" line stripped) into a <see cref="UiHierarchy" />.</summary>
    public static UiHierarchy ParseHierarchy(string rawXml)
    {
        ArgumentNullException.ThrowIfNull(rawXml);

        var suffixIndex = rawXml.IndexOf(DumpedToSuffix, StringComparison.Ordinal);
        var xml = (suffixIndex >= 0 ? rawXml[..suffixIndex] : rawXml).Trim();

        var document = XDocument.Parse(xml);
        var hierarchyElement = document.Root ?? throw new InvalidOperationException("Fixture XML has no root element.");
        var rotation = ParseIntAttribute(hierarchyElement, "rotation");

        var children = hierarchyElement.Elements("node").Select(ParseNode).ToList();
        var syntheticRoot = new UiNode(
            Index: 0,
            ClassName: "hierarchy",
            Package: string.Empty,
            ResourceId: string.Empty,
            Text: string.Empty,
            ContentDescription: string.Empty,
            Bounds: default,
            Clickable: false,
            Enabled: true,
            Focused: false,
            Scrollable: false,
            Selected: false,
            Checked: false,
            NotAccessibilityFriendly: false,
            Children: children);

        var linkedRoot = LinkParents(syntheticRoot, parent: null);
        return new UiHierarchy(linkedRoot, rotation, rawXml);
    }

    private static UiNode ParseNode(XElement element)
    {
        var children = element.Elements("node").Select(ParseNode).ToList();
        return new UiNode(
            Index: ParseIntAttribute(element, "index"),
            ClassName: Attr(element, "class"),
            Package: Attr(element, "package"),
            ResourceId: Attr(element, "resource-id"),
            Text: Attr(element, "text"),
            ContentDescription: Attr(element, "content-desc"),
            Bounds: ParseBounds(Attr(element, "bounds")),
            Clickable: ParseBoolAttribute(element, "clickable"),
            Enabled: ParseBoolAttribute(element, "enabled", defaultValue: true),
            Focused: ParseBoolAttribute(element, "focused"),
            Scrollable: ParseBoolAttribute(element, "scrollable"),
            Selected: ParseBoolAttribute(element, "selected"),
            Checked: ParseBoolAttribute(element, "checked"),
            NotAccessibilityFriendly: ParseBoolAttribute(element, "NAF"),
            Children: children);
    }

    /// <summary>Rebuilds a node tree bottom-up, setting <see cref="UiNode.Parent" /> on every node.</summary>
    private static UiNode LinkParents(UiNode node, UiNode? parent)
    {
        var self = node with { Parent = parent };
        if (self.Children.Count == 0)
        {
            return self;
        }

        var relinkedChildren = self.Children.Select(child => LinkParents(child, self)).ToList();
        return self with { Children = relinkedChildren };
    }

    private static string Attr(XElement element, string name) => element.Attribute(name)?.Value ?? string.Empty;

    private static bool ParseBoolAttribute(XElement element, string name, bool defaultValue = false)
    {
        var value = element.Attribute(name)?.Value;
        return value is null ? defaultValue : string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
    }

    private static int ParseIntAttribute(XElement element, string name)
    {
        var value = element.Attribute(name)?.Value;
        return value is null ? 0 : int.Parse(value, NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    private static UiBounds ParseBounds(string bounds)
    {
        // Format: "[l,t][r,b]"
        if (string.IsNullOrEmpty(bounds))
        {
            return default;
        }

        var parts = bounds.Replace("][", ",", StringComparison.Ordinal).Trim('[', ']').Split(',');
        if (parts.Length != 4)
        {
            return default;
        }

        return new UiBounds(
            int.Parse(parts[0], CultureInfo.InvariantCulture),
            int.Parse(parts[1], CultureInfo.InvariantCulture),
            int.Parse(parts[2], CultureInfo.InvariantCulture),
            int.Parse(parts[3], CultureInfo.InvariantCulture));
    }
}
