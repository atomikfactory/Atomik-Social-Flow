namespace AtomikSocialFlow.Infrastructure.Adb.Abstractions;

/// <summary>Rectangle in screen pixels as reported by UIAutomator (<c>[left,top][right,bottom]</c>).</summary>
public readonly record struct UiBounds(int Left, int Top, int Right, int Bottom)
{
    /// <summary>Width in pixels.</summary>
    public int Width => Right - Left;

    /// <summary>Height in pixels.</summary>
    public int Height => Bottom - Top;

    /// <summary>Centre point, used as the default tap target.</summary>
    public UiPoint Center => new(Left + Width / 2, Top + Height / 2);

    /// <summary>Point at a horizontal fraction of the bounds (0 = left edge, 1 = right edge), vertically centred. Used for sliders.</summary>
    public UiPoint PointAtHorizontalFraction(double fraction)
    {
        var clamped = Math.Clamp(fraction, 0d, 1d);
        return new UiPoint(Left + (int)Math.Round(Width * clamped), Top + Height / 2);
    }

    /// <summary>True when <paramref name="other"/> lies entirely inside these bounds.</summary>
    public bool Contains(UiBounds other) =>
        other.Left >= Left && other.Top >= Top && other.Right <= Right && other.Bottom <= Bottom;

    /// <summary>True when the point lies inside the bounds.</summary>
    public bool Contains(UiPoint point) =>
        point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;
}

/// <summary>
/// One node of the UIAutomator accessibility tree. Attribute names mirror the XML dump so fixtures
/// map one-to-one. <see cref="ResourceId"/> keeps the full form (<c>package:id/name</c>).
/// </summary>
public sealed record UiNode(
    int Index,
    string ClassName,
    string Package,
    string ResourceId,
    string Text,
    string ContentDescription,
    UiBounds Bounds,
    bool Clickable,
    bool Enabled,
    bool Focused,
    bool Scrollable,
    bool Selected,
    bool Checked,
    bool NotAccessibilityFriendly,
    IReadOnlyList<UiNode> Children)
{
    /// <summary>Set by the parser after construction so callers can walk upwards (e.g. find the clickable ancestor of a thumbnail).</summary>
    public UiNode? Parent { get; init; }

    /// <summary>Depth-first enumeration of this node and all descendants.</summary>
    public IEnumerable<UiNode> DescendantsAndSelf()
    {
        yield return this;
        foreach (var child in Children)
        {
            foreach (var node in child.DescendantsAndSelf())
            {
                yield return node;
            }
        }
    }

    /// <summary>Walks up to the nearest ancestor (or self) that is clickable.</summary>
    public UiNode? ClickableSelfOrAncestor()
    {
        for (var node = this; node is not null; node = node.Parent)
        {
            if (node.Clickable)
            {
                return node;
            }
        }

        return null;
    }

    /// <summary>Convenience: the resource id without the <c>package:id/</c> prefix.</summary>
    public string ShortResourceId
    {
        get
        {
            var slash = ResourceId.LastIndexOf('/');
            return slash < 0 ? ResourceId : ResourceId[(slash + 1)..];
        }
    }
}

/// <summary>Parsed UIAutomator dump.</summary>
public sealed class UiHierarchy
{
    /// <summary>Creates a hierarchy from its parsed root node and screen rotation.</summary>
    public UiHierarchy(UiNode root, int rotation, string rawXml)
    {
        Root = root;
        Rotation = rotation;
        RawXml = rawXml;
    }

    /// <summary>The synthetic <c>hierarchy</c> root; its children are the stacked window layers, last child on top.</summary>
    public UiNode Root { get; }

    /// <summary>Screen rotation as reported by the dump (0-3).</summary>
    public int Rotation { get; }

    /// <summary>Original XML, kept for diagnostics bundles and fixture recording.</summary>
    public string RawXml { get; }

    /// <summary>All nodes, depth first, layers in dump order (topmost layer last).</summary>
    public IEnumerable<UiNode> AllNodes() => Root.DescendantsAndSelf().Skip(1);

    /// <summary>All nodes matching a predicate.</summary>
    public IEnumerable<UiNode> Find(Func<UiNode, bool> predicate) => AllNodes().Where(predicate);

    /// <summary>First node whose full or short resource id equals <paramref name="resourceId"/>.</summary>
    public UiNode? FindByResourceId(string resourceId) =>
        AllNodes().FirstOrDefault(n =>
            string.Equals(n.ResourceId, resourceId, StringComparison.Ordinal)
            || string.Equals(n.ShortResourceId, resourceId, StringComparison.Ordinal));

    /// <summary>First node whose content description equals <paramref name="contentDescription"/>.</summary>
    public UiNode? FindByContentDescription(string contentDescription) =>
        AllNodes().FirstOrDefault(n => string.Equals(n.ContentDescription, contentDescription, StringComparison.Ordinal));

    /// <summary>First node whose text equals <paramref name="text"/>.</summary>
    public UiNode? FindByText(string text) =>
        AllNodes().FirstOrDefault(n => string.Equals(n.Text, text, StringComparison.Ordinal));
}
