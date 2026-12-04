namespace AtomikSocialFlow.Platforms.Android.Selectors;

// These are plain JSON DTOs (docs/plan/03-domain-and-interfaces.md §5); deserialized with
// PropertyNameCaseInsensitive so "resourceId" maps onto ResourceId etc. Internal: only
// SelectorCatalog.Parse/Load (the public surface) should be used by callers.

/// <summary>Root document shape of a selector catalog JSON file.</summary>
internal sealed class SelectorCatalogDocument
{
    public int SchemaVersion { get; set; }

    public string App { get; set; } = string.Empty;

    public string? AppVersionRange { get; set; }

    public Dictionary<string, SelectorDocumentEntry> Selectors { get; set; } = new(StringComparer.Ordinal);

    public Dictionary<string, ScreenDocumentEntry> Screens { get; set; } = new(StringComparer.Ordinal);
}

/// <summary>JSON shape of one entry under <c>selectors</c>.</summary>
internal sealed class SelectorDocumentEntry
{
    public bool Forbidden { get; set; }

    public bool ReleaseControl { get; set; }

    public List<StrategyDocumentEntry> Strategies { get; set; } = [];
}

/// <summary>JSON shape of one entry in a selector's <c>strategies</c> array.</summary>
internal sealed class StrategyDocumentEntry
{
    public string? ResourceId { get; set; }

    public string? ContentDesc { get; set; }

    public string? ContentDescRegex { get; set; }

    public string? Text { get; set; }

    public string? TextRegex { get; set; }

    public string? ClassName { get; set; }

    public int? Index { get; set; }

    public int? NafRowIndex { get; set; }

    public string? ContainerResourceId { get; set; }

    public int? MinHeight { get; set; }
}

/// <summary>JSON shape of one entry under <c>screens</c>.</summary>
internal sealed class ScreenDocumentEntry
{
    public string? ActivityRegex { get; set; }

    public List<string>? RequiredSelectors { get; set; }

    public List<string>? AnySelectors { get; set; }

    public List<string>? ForbiddenSelectors { get; set; }

    public string? CorrespondingState { get; set; }

    public string? LayerRootResourceId { get; set; }

    public int LayerPriority { get; set; }
}
