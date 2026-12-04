using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android;

/// <summary>Creates <see cref="UiDriver" />s over the shared adb client and clock. The selector catalog is
/// supplied per call by the platform automation, so YouTube, Instagram and TikTok can share one factory.</summary>
public sealed class UiDriverFactory(IAdbClient adbClient, IClock clock, ILoggerFactory loggerFactory) : IUiDriverFactory
{
    private readonly IAdbClient _adbClient = adbClient;
    private readonly IClock _clock = clock;
    private readonly ILoggerFactory _loggerFactory = loggerFactory;

    /// <inheritdoc />
    public UiDriver Create(string serial, SelectorCatalog catalog) => new(_adbClient, _clock, catalog, serial, _loggerFactory.CreateLogger<UiDriver>());
}
