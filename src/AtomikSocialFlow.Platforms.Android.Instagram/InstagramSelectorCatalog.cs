using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>The Instagram selector catalog as its own DI type, so that several platforms can live in one
/// container without their <see cref="SelectorCatalog" /> registrations overwriting each other (the last
/// registered catalog used to win for every platform's <see cref="UiDriver" />).</summary>
public sealed class InstagramSelectorCatalog(SelectorCatalog value)
{
    /// <summary>The loaded catalog.</summary>
    public SelectorCatalog Value { get; } = value;
}
