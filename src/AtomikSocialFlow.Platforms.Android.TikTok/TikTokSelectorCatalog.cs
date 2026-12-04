using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>The TikTok selector catalog as its own DI type, so that several platforms can live in one
/// container without their <see cref="SelectorCatalog" /> registrations overwriting each other.</summary>
public sealed class TikTokSelectorCatalog(SelectorCatalog value)
{
    /// <summary>The loaded catalog.</summary>
    public SelectorCatalog Value { get; } = value;
}
