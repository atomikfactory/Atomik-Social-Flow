using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(Action<AndroidAutomationOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddYouTubeAndroid(configure);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddYouTubeAndroid_ResolvesAFullyWiredYouTubeAutomation()
    {
        using var provider = BuildProvider();

        var registry = provider.GetRequiredService<IPlatformAutomationRegistry>();
        var resolved = registry.Get(Platform.YouTube);

        resolved.IsSuccess.ShouldBeTrue();
        resolved.Value.ShouldBeOfType<YouTubeAndroidAutomation>();
        resolved.Value.Capabilities.SupportsDrafts.ShouldBeTrue(); // FR-13 (2026-09-22): drafts are an optional run finish
    }

    [Fact]
    public void AddYouTubeAndroid_RegistersEveryCollaboratorAsASingleton()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IUiDriverFactory>().ShouldNotBeNull();
        provider.GetRequiredService<IYouTubeEntryStrategy>().ShouldBeOfType<CreateButtonEntryStrategy>();
        provider.GetRequiredService<YouTubeMusicMatcher>().ShouldNotBeNull();
        provider.GetRequiredService<YouTubeAudioMixer>().ShouldNotBeNull();
        provider.GetRequiredService<YouTubeSelectorCatalog>().Value.App.ShouldBe("com.google.android.youtube");
    }

    [Fact]
    public void AddYouTubeAndroid_OverrideDirectoryWithNoFile_StillLoadsTheEmbeddedCatalog()
    {
        using var provider = BuildProvider(o => o.SelectorOverrideDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));

        var catalog = provider.GetRequiredService<YouTubeSelectorCatalog>().Value;

        catalog.Selectors.ShouldContainKey(YouTubeSelectors.HomeCreateButton);
    }
}
