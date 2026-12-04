using System.Reflection;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>Loads the embedded <c>tiktok.selectors.json</c> catalog, honoring an optional override
/// directory (docs/updating-selectors.md).</summary>
public static class TikTokSelectorCatalogLoader
{
    /// <summary>The embedded resource name of the shipped catalog.</summary>
    public const string EmbeddedResourceName = "AtomikSocialFlow.Platforms.Android.TikTok.Selectors.tiktok.selectors.json";

    /// <summary>The file name an override directory must use to replace the shipped catalog.</summary>
    public const string OverrideFileName = "tiktok.selectors.json";

    /// <summary>Loads the catalog, preferring <paramref name="overrideDirectory" />'s file when present.</summary>
    public static Result<SelectorCatalog> Load(string? overrideDirectory = null, ILogger? logger = null) =>
        SelectorCatalog.Load(
            typeof(TikTokSelectorCatalogLoader).GetTypeInfo().Assembly,
            EmbeddedResourceName,
            OverrideFileName,
            overrideDirectory,
            logger ?? NullLogger.Instance);
}
