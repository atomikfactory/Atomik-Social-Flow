using AtomikSocialFlow.Application;
using AtomikSocialFlow.Platforms.Android.Selectors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>Wires up the Instagram Android automation. Requires <see cref="AtomikSocialFlow.Infrastructure.Adb.Abstractions.IAdbClient" />
/// and <see cref="IClock" /> to already be registered by the caller (shared cross-platform
/// infrastructure, not Instagram-specific). <see cref="IUiDriverFactory" /> and
/// <see cref="IPlatformAutomationRegistry" /> are also shared: they are registered with
/// <c>TryAddSingleton</c> so calling both <c>AddYouTubeAndroid</c> and this method on the same
/// <see cref="IServiceCollection" /> registers each of them exactly once.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the selector catalog, <see cref="IUiDriverFactory" /> (if not already
    /// registered), the Instagram <see cref="IMobilePlatformAutomation" />, its
    /// <see cref="IMusicMatcher" />/<see cref="IAudioMixer" /> collaborators, and an
    /// <see cref="IPlatformAutomationRegistry" /> (if not already registered) built from every
    /// registered automation.</summary>
    public static IServiceCollection AddInstagramAndroid(this IServiceCollection services, Action<AndroidAutomationOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var options = new AndroidAutomationOptions();
        configure?.Invoke(options);

        services.AddSingleton(sp =>
        {
            var logger = sp.GetRequiredService<ILogger<SelectorCatalog>>();
            var loaded = InstagramSelectorCatalogLoader.Load(options.SelectorOverrideDirectory, logger);
            if (loaded.IsFailure)
            {
                throw new InvalidOperationException($"Failed to load the Instagram selector catalog: {loaded.Error}.");
            }

            return new InstagramSelectorCatalog(loaded.Value);
        });

        services.TryAddSingleton<IUiDriverFactory, UiDriverFactory>();
        services.AddSingleton(options);
        services.AddSingleton<InstagramMusicMatcher>();
        services.AddSingleton<InstagramAudioMixer>();
        services.AddSingleton<IMobilePlatformAutomation, InstagramAndroidAutomation>();
        services.TryAddSingleton<IPlatformAutomationRegistry, PlatformAutomationRegistry>();

        return services;
    }
}
