using System.Reflection;
using System.Text.Json;
using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.Selectors;

/// <summary>
/// The parsed set of selectors and screens for one platform app, loaded from an embedded JSON
/// resource with an optional override file (an override, when present, replaces the embedded
/// document entirely and is logged at Information level) — docs/plan/03-domain-and-interfaces.md §5.
/// </summary>
public sealed class SelectorCatalog
{
    private static readonly JsonSerializerOptions _jsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly Dictionary<string, SelectorDefinition> _selectors;
    private readonly Dictionary<string, ScreenDefinition> _screens;

    private SelectorCatalog(
        string app,
        string? appVersionRange,
        Dictionary<string, SelectorDefinition> selectors,
        Dictionary<string, ScreenDefinition> screens)
    {
        App = app;
        AppVersionRange = appVersionRange;
        _selectors = selectors;
        _screens = screens;
    }

    /// <summary>The Android package this catalog targets, e.g. <c>com.google.android.youtube</c>.</summary>
    public string App { get; }

    /// <summary>The raw <c>appVersionRange</c> clause from the document, if any.</summary>
    public string? AppVersionRange { get; }

    /// <summary>Every selector, by name.</summary>
    public IReadOnlyDictionary<string, SelectorDefinition> Selectors => _selectors;

    /// <summary>Every screen, by name.</summary>
    public IReadOnlyDictionary<string, ScreenDefinition> Screens => _screens;

    /// <summary>The selector named <paramref name="name" />. Throws if unknown: referencing an
    /// undefined selector name is a coding error in a page object, not an expected runtime failure.</summary>
    public SelectorDefinition GetSelector(string name)
    {
        if (_selectors.TryGetValue(name, out var selector))
        {
            return selector;
        }

        throw new KeyNotFoundException(
            $"No selector named '{name}' in the catalog for '{App}'. Known selectors: {string.Join(", ", _selectors.Keys)}.");
    }

    /// <summary>The screen named <paramref name="name" />, or null when unknown.</summary>
    public ScreenDefinition? TryGetScreen(string name) => _screens.GetValueOrDefault(name);

    /// <summary>Parses a selector catalog from raw JSON text.</summary>
    public static Result<SelectorCatalog> Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        SelectorCatalogDocument? document;
        try
        {
            document = JsonSerializer.Deserialize<SelectorCatalogDocument>(json, _jsonOptions);
        }
        catch (JsonException ex)
        {
            return new Error(AutomationErrorCodes.CatalogInvalid, $"Selector catalog JSON is invalid: {ex.Message}");
        }

        if (document is null)
        {
            return new Error(AutomationErrorCodes.CatalogInvalid, "Selector catalog JSON deserialized to null.");
        }

        try
        {
            var selectors = document.Selectors.ToDictionary(
                pair => pair.Key,
                pair => ToSelectorDefinition(pair.Key, pair.Value),
                StringComparer.Ordinal);

            var screens = document.Screens.ToDictionary(
                pair => pair.Key,
                pair => ToScreenDefinition(pair.Key, pair.Value),
                StringComparer.Ordinal);

            return new SelectorCatalog(document.App, document.AppVersionRange, selectors, screens);
        }
        catch (FormatException ex)
        {
            return new Error(AutomationErrorCodes.CatalogInvalid, ex.Message);
        }
    }

    /// <summary>
    /// Loads a selector catalog from an embedded resource in <paramref name="assembly" />, unless a
    /// file named <paramref name="overrideFileName" /> exists under <paramref name="overrideDirectory" />,
    /// in which case that file wins (logged at Information level).
    /// </summary>
    public static Result<SelectorCatalog> Load(
        Assembly assembly,
        string embeddedResourceName,
        string overrideFileName,
        string? overrideDirectory,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(embeddedResourceName);
        ArgumentNullException.ThrowIfNull(overrideFileName);
        ArgumentNullException.ThrowIfNull(logger);

        if (overrideDirectory is not null)
        {
            var overridePath = Path.Combine(overrideDirectory, overrideFileName);
            if (File.Exists(overridePath))
            {
                if (logger.IsEnabled(LogLevel.Information))
                {
                    logger.LogInformation("Using selector catalog override at {OverridePath}", overridePath);
                }

                return Parse(File.ReadAllText(overridePath));
            }
        }

        using var stream = assembly.GetManifestResourceStream(embeddedResourceName);
        if (stream is null)
        {
            return new Error(
                AutomationErrorCodes.CatalogInvalid,
                $"Embedded selector resource '{embeddedResourceName}' was not found in {assembly.GetName().Name}.");
        }

        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd());
    }

    private static SelectorDefinition ToSelectorDefinition(string name, SelectorDocumentEntry entry)
    {
        var strategies = entry.Strategies.Select(ToStrategy).ToList();
        if (entry.ReleaseControl)
        {
            ValidateReleaseControl(name, entry.Forbidden, strategies);
        }

        return new SelectorDefinition(name, entry.Forbidden, strategies, entry.ReleaseControl);
    }

    /// <summary>docs/plan/12 §3 layer 1: a <c>releaseControl</c> flag opens the one exception to "forbidden", so it is only accepted
    /// on a selector that is also <c>forbidden</c> and that can only ever resolve to an element identified by its own id, text or
    /// content description (no index, row position, height, class-only or regular-expression strategy that could drift onto a
    /// neighbouring control).</summary>
    private static void ValidateReleaseControl(string name, bool forbidden, List<SelectorStrategy> strategies)
    {
        if (!forbidden)
        {
            throw new FormatException($"Selector '{name}' sets releaseControl but is not forbidden.");
        }

        if (strategies.Count == 0)
        {
            throw new FormatException($"Selector '{name}' sets releaseControl but has no strategy.");
        }

        foreach (var strategy in strategies)
        {
            var positional = strategy.Index is not null || strategy.NafRowIndex is not null
                || strategy.ContainerResourceId is not null || strategy.MinHeight is not null;
            var pattern = strategy.TextRegex is not null || strategy.ContentDescRegex is not null;
            var exact = strategy.ResourceId is not null || strategy.Text is not null || strategy.ContentDesc is not null;
            if (positional || pattern || !exact)
            {
                throw new FormatException(
                    $"Selector '{name}' sets releaseControl but strategy '{strategy.Kind}' is not an exact id/text/content-description match.");
            }
        }
    }

    private static SelectorStrategy ToStrategy(StrategyDocumentEntry entry) => new(
        ResourceId: entry.ResourceId,
        ContentDesc: entry.ContentDesc,
        ContentDescRegex: entry.ContentDescRegex,
        Text: entry.Text,
        TextRegex: entry.TextRegex,
        ClassName: entry.ClassName,
        Index: entry.Index,
        NafRowIndex: entry.NafRowIndex,
        ContainerResourceId: entry.ContainerResourceId,
        MinHeight: entry.MinHeight);

    private static ScreenDefinition ToScreenDefinition(string name, ScreenDocumentEntry entry)
    {
        WorkflowState? state = null;
        if (!string.IsNullOrWhiteSpace(entry.CorrespondingState))
        {
            if (!Enum.TryParse<WorkflowState>(entry.CorrespondingState, ignoreCase: true, out var parsed))
            {
                throw new FormatException($"Screen '{name}' has an unrecognized correspondingState '{entry.CorrespondingState}'.");
            }

            state = parsed;
        }

        return new ScreenDefinition(
            name,
            entry.ActivityRegex,
            entry.RequiredSelectors ?? [],
            entry.AnySelectors ?? [],
            entry.ForbiddenSelectors,
            state,
            entry.LayerRootResourceId,
            entry.LayerPriority);
    }
}
