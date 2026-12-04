using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Parsing;

/// <summary>Parses <c>exec-out uiautomator dump /dev/tty</c> output into a <see cref="UiHierarchy" />.</summary>
internal static partial class UiHierarchyParser
{
    private const string DumpConfirmationMarker = "UI hierchary dumped to: /dev/tty";

    // UiNode.Parent is an init-only property (see Abstractions/UiHierarchy.cs, owned by the orchestrator)
    // with no public mutator, and there is no way to construct a fully self-consistent immutable tree
    // with back-pointers in one pass (a node's Children must exist before it does, but its children's
    // Parent must reference it). The tree is therefore built bottom-up with every Parent left at its
    // default (null), then this single field is stamped in a second, top-down pass directly onto the
    // already-built instances so every node in the final tree shares one consistent object graph.
    private static readonly FieldInfo _parentBackingField =
        typeof(UiNode).GetField("<Parent>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)
        ?? throw new InvalidOperationException("UiNode.Parent backing field not found; UiNode's shape may have changed.");

    /// <summary>Parses a UIAutomator XML dump, tolerating the "UI hierchary dumped to: /dev/tty"
    /// confirmation line adb appends. Returns <see cref="AdbErrorCodes.UiNotIdle" /> when UIAutomator
    /// reported it could not reach an idle state, and <see cref="AdbErrorCodes.ParseError" /> for an
    /// empty or malformed dump.</summary>
    public static Result<UiHierarchy> Parse(string dumpOutput)
    {
        ArgumentNullException.ThrowIfNull(dumpOutput);

        var trimmed = dumpOutput.Replace(DumpConfirmationMarker, string.Empty, StringComparison.Ordinal).Trim();

        if (trimmed.Contains("ERROR: could not get idle state", StringComparison.Ordinal))
        {
            return new Error(AdbErrorCodes.UiNotIdle, "UIAutomator could not reach an idle state (a video preview may be playing).");
        }

        if (trimmed.Length == 0)
        {
            return new Error(AdbErrorCodes.ParseError, "The UI dump was empty.");
        }

        XDocument document;
        try
        {
            document = XDocument.Parse(trimmed);
        }
        catch (XmlException ex)
        {
            return new Error(AdbErrorCodes.ParseError, $"The UI dump XML could not be parsed: {ex.Message}");
        }

        var hierarchyElement = document.Root;
        if (hierarchyElement is null || !string.Equals(hierarchyElement.Name.LocalName, "hierarchy", StringComparison.Ordinal))
        {
            return new Error(AdbErrorCodes.ParseError, "The UI dump did not contain a <hierarchy> root element.");
        }

        var rotation = ParseIntAttribute(hierarchyElement, "rotation");
        var layers = hierarchyElement.Elements("node").Select(BuildNode).ToArray();
        var root = new UiNode(
            Index: 0,
            ClassName: string.Empty,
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
            Children: layers);

        StampParents(root, null);

        return new UiHierarchy(root, rotation, trimmed);
    }

    private static UiNode BuildNode(XElement element)
    {
        var children = element.Elements("node").Select(BuildNode).ToArray();
        return new UiNode(
            Index: ParseIntAttribute(element, "index"),
            ClassName: Attr(element, "class"),
            Package: Attr(element, "package"),
            ResourceId: Attr(element, "resource-id"),
            Text: Attr(element, "text"),
            ContentDescription: Attr(element, "content-desc"),
            Bounds: ParseBounds(Attr(element, "bounds")),
            Clickable: AttrBool(element, "clickable"),
            Enabled: AttrBool(element, "enabled"),
            Focused: AttrBool(element, "focused"),
            Scrollable: AttrBool(element, "scrollable"),
            Selected: AttrBool(element, "selected"),
            Checked: AttrBool(element, "checked"),
            NotAccessibilityFriendly: AttrBool(element, "NAF"),
            Children: children);
    }

    private static void StampParents(UiNode node, UiNode? parent)
    {
        _parentBackingField.SetValue(node, parent);
        foreach (var child in node.Children)
        {
            StampParents(child, node);
        }
    }

    private static string Attr(XElement element, string name) => (string?)element.Attribute(name) ?? string.Empty;

    private static bool AttrBool(XElement element, string name) =>
        string.Equals(Attr(element, name), "true", StringComparison.OrdinalIgnoreCase);

    private static int ParseIntAttribute(XElement element, string name) =>
        int.TryParse(Attr(element, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 0;

    private static UiBounds ParseBounds(string text)
    {
        var match = BoundsPattern().Match(text);
        if (!match.Success)
        {
            return default;
        }

        return new UiBounds(
            int.Parse(match.Groups["l"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["t"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["r"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["b"].Value, CultureInfo.InvariantCulture));
    }

    [GeneratedRegex(@"^\[(?<l>-?\d+),(?<t>-?\d+)\]\[(?<r>-?\d+),(?<b>-?\d+)\]$")]
    private static partial Regex BoundsPattern();
}
