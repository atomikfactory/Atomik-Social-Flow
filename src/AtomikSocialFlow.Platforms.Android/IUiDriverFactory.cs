namespace AtomikSocialFlow.Platforms.Android;

/// <summary>Creates a <see cref="UiDriver" /> bound to one device serial for the lifetime of a
/// platform session.</summary>
public interface IUiDriverFactory
{
    /// <summary>Creates a driver for <paramref name="serial" />.</summary>
    /// <summary>Creates a driver bound to <paramref name="serial" /> that resolves selectors and screens against
    /// <paramref name="catalog" /> — each platform passes its own catalog, so several platforms share one factory.</summary>
    UiDriver Create(string serial, Selectors.SelectorCatalog catalog);
}
