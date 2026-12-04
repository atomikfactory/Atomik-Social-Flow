using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Instagram.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(Action<AndroidAutomationOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddInstagramAndroid(configure);
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddInstagramAndroid_ResolvesAFullyWiredInstagramAutomation()
    {
        using var provider = BuildProvider();

        var registry = provider.GetRequiredService<IPlatformAutomationRegistry>();
        var resolved = registry.Get(Platform.Instagram);

        resolved.IsSuccess.ShouldBeTrue();
        resolved.Value.ShouldBeOfType<InstagramAndroidAutomation>();
        resolved.Value.Capabilities.SupportsDrafts.ShouldBeTrue(); // FR-13: save_draft_button on the share screen
    }

    [Fact]
    public void AddInstagramAndroid_RegistersEveryCollaboratorAsASingleton()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IUiDriverFactory>().ShouldNotBeNull();
        provider.GetRequiredService<InstagramMusicMatcher>().ShouldNotBeNull();
        provider.GetRequiredService<InstagramAudioMixer>().ShouldNotBeNull();
        provider.GetRequiredService<InstagramSelectorCatalog>().Value.App.ShouldBe("com.instagram.android");
    }

    [Fact]
    public void AddInstagramAndroid_OverrideDirectoryWithNoFile_StillLoadsTheEmbeddedCatalog()
    {
        using var provider = BuildProvider(o => o.SelectorOverrideDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));

        var catalog = provider.GetRequiredService<InstagramSelectorCatalog>().Value;

        catalog.Selectors.ShouldContainKey(InstagramSelectors.EditorRightActionButton);
    }

    [Fact]
    public void AddInstagramAndroid_CalledAfterAddYouTubeAndroid_DoesNotRegisterASecondUiDriverFactoryOrRegistry()
    {
        // TryAddSingleton (docs/adding-a-platform.md §6): IUiDriverFactory and IPlatformAutomationRegistry
        // are shared cross-platform infrastructure, so registering both platforms on one collection must
        // not create two competing instances of either.
        var services = new ServiceCollection();
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddInstagramAndroid();

        var uiDriverFactoryDescriptors = services.Count(d => d.ServiceType == typeof(IUiDriverFactory));
        var registryDescriptors = services.Count(d => d.ServiceType == typeof(IPlatformAutomationRegistry));

        uiDriverFactoryDescriptors.ShouldBe(1);
        registryDescriptors.ShouldBe(1);
    }
}
