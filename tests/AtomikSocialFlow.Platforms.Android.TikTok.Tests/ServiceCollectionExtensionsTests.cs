using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.TikTok.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(Action<TikTokAutomationOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddTikTokAndroid(configure);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddTikTokAndroid_ResolvesAFullyWiredTikTokAutomation()
    {
        using var provider = BuildProvider();

        var registry = provider.GetRequiredService<IPlatformAutomationRegistry>();
        var resolved = registry.Get(Platform.TikTok);

        resolved.IsSuccess.ShouldBeTrue();
        resolved.Value.ShouldBeOfType<TikTokAndroidAutomation>();
        resolved.Value.Capabilities.SupportsDrafts.ShouldBeTrue(); // FR-13
        resolved.Value.Capabilities.RestrictsVisibility.ShouldBeFalse(); // 2026-09-28: TikTok no longer restricts visibility (reverses FR-14 for TikTok only)
    }

    [Fact]
    public void AddTikTokAndroid_RegistersEveryCollaboratorAsASingleton()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IUiDriverFactory>().ShouldNotBeNull();
        provider.GetRequiredService<TikTokMusicMatcher>().ShouldNotBeNull();
        provider.GetRequiredService<TikTokAudioMixer>().ShouldNotBeNull();
        provider.GetRequiredService<TikTokSelectorCatalog>().Value.App.ShouldBe("com.zhiliaoapp.musically");
    }

    [Fact]
    public void AddTikTokAndroid_OverrideDirectoryWithNoFile_StillLoadsTheEmbeddedCatalog()
    {
        using var provider = BuildProvider(o => o.SelectorOverrideDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));

        var catalog = provider.GetRequiredService<TikTokSelectorCatalog>().Value;

        catalog.Selectors.ShouldContainKey(TikTokSelectors.EditorSoundButton);
    }

    [Fact]
    public void AddTikTokAndroid_CalledAfterIUiDriverFactoryAlreadyRegistered_DoesNotReplaceIt()
    {
        // docs/adding-a-platform.md §6: TryAddSingleton must not collide with another platform's
        // registration of the same shared, cross-platform IUiDriverFactory/IPlatformAutomationRegistry.
        var services = new ServiceCollection();
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

        var preRegisteredFactory = new StubUiDriverFactory();
        services.AddSingleton<IUiDriverFactory>(preRegisteredFactory);

        services.AddTikTokAndroid();
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IUiDriverFactory>().ShouldBeSameAs(preRegisteredFactory);
    }

    private sealed class StubUiDriverFactory : IUiDriverFactory
    {
        public UiDriver Create(string serial, Selectors.SelectorCatalog catalog) => throw new NotSupportedException("Not used by this test.");
    }
}
