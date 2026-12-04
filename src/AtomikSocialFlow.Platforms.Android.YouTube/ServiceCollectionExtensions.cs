using AtomikSocialFlow.Application;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>Wires up the YouTube Android automation. Requires <see cref="AtomikSocialFlow.Infrastructure.Adb.Abstractions.IAdbClient" />
/// and <see cref="IClock" /> to already be registered by the caller (they are shared cross-platform
/// infrastructure, not YouTube-specific).</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the selector catalog, <see cref="IUiDriverFactory" />, the YouTube
    /// <see cref="IMobilePlatformAutomation" />, its <see cref="IMusicMatcher" />/<see cref="IAudioMixer" />
    /// collaborators, and an <see cref="IPlatformAutomationRegistry" /> built from every registered
    /// automation.</summary>
    public static IServiceCollection AddYouTubeAndroid(this IServiceCollection services, Action<AndroidAutomationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        // Platform-specific types are registered under their own concrete types, never under the shared
        // interfaces (IMusicMatcher, IAudioMixer, SelectorCatalog): with several platforms in one container the
        // last interface registration would win for every platform.
        var options = new AndroidAutomationOptions();
        configure?.Invoke(options);

        services.AddSingleton(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<SelectorCatalog>>();
            var loaded = YouTubeSelectorCatalogLoader.Load(options.SelectorOverrideDirectory, logger);
            if (loaded.IsFailure)
            {
                throw new InvalidOperationException($"Failed to load the YouTube selector catalog: {loaded.Error}.");
            }

            return new YouTubeSelectorCatalog(loaded.Value);
        });

        services.TryAddSingleton<IUiDriverFactory, UiDriverFactory>();
        services.AddSingleton(options);
        services.AddSingleton<IYouTubeEntryStrategy, CreateButtonEntryStrategy>();
        services.AddSingleton<YouTubeMusicMatcher>();
        services.AddSingleton<YouTubeAudioMixer>();
        services.AddSingleton<IMobilePlatformAutomation, YouTubeAndroidAutomation>();
        services.TryAddSingleton<IPlatformAutomationRegistry, PlatformAutomationRegistry>();

        return services;
    }
}
