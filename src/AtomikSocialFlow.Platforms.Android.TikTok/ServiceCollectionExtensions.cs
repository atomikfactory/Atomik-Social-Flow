using AtomikSocialFlow.Application;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>Wires up the TikTok Android automation. Requires <see cref="AtomikSocialFlow.Infrastructure.Adb.Abstractions.IAdbClient" />
/// and <see cref="IClock" /> to already be registered by the caller (they are shared cross-platform
/// infrastructure, not TikTok-specific).</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the selector catalog, <see cref="IUiDriverFactory" /> (only if not already
    /// registered by another platform — <c>TryAddSingleton</c>, docs/adding-a-platform.md §6), the
    /// TikTok <see cref="IMobilePlatformAutomation" />, its
    /// <see cref="IMusicMatcher" />/<see cref="IAudioMixer" /> collaborators, and an
    /// <see cref="IPlatformAutomationRegistry" /> built from every registered automation.</summary>
    public static IServiceCollection AddTikTokAndroid(this IServiceCollection services, Action<TikTokAutomationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new TikTokAutomationOptions();
        configure?.Invoke(options);

        services.AddSingleton(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<SelectorCatalog>>();
            var loaded = TikTokSelectorCatalogLoader.Load(options.SelectorOverrideDirectory, logger);
            if (loaded.IsFailure)
            {
                throw new InvalidOperationException($"Failed to load the TikTok selector catalog: {loaded.Error}.");
            }

            return new TikTokSelectorCatalog(loaded.Value);
        });

        services.TryAddSingleton<IUiDriverFactory, UiDriverFactory>();
        services.AddSingleton(options);
        services.AddSingleton<TikTokMusicMatcher>();
        services.AddSingleton<TikTokAudioMixer>();
        services.AddSingleton<IMobilePlatformAutomation, TikTokAndroidAutomation>();
        services.TryAddSingleton<IPlatformAutomationRegistry, PlatformAutomationRegistry>();

        return services;
    }
}
