using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.Tests;

public sealed class PlatformAutomationRegistryTests
{
    [Fact]
    public void Get_RegisteredPlatform_ReturnsIt()
    {
        var youTube = new FakePlatformAutomation { Platform = Platform.YouTube };
        var registry = new PlatformAutomationRegistry([youTube]);

        var result = registry.Get(Platform.YouTube);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeSameAs(youTube);
    }

    [Fact]
    public void Get_UnregisteredPlatform_FailsWithPlatformNotRegistered()
    {
        var registry = new PlatformAutomationRegistry([new FakePlatformAutomation { Platform = Platform.YouTube }]);

        var result = registry.Get(Platform.Instagram);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.PlatformNotRegistered);
    }

    [Fact]
    public void All_ReturnsCapabilitiesOfEveryRegisteredAutomation()
    {
        var youTube = new FakePlatformAutomation { Platform = Platform.YouTube };
        var registry = new PlatformAutomationRegistry([youTube]);

        var all = registry.All();

        all.ShouldHaveSingleItem();
        all[0].Platform.ShouldBe(Platform.YouTube);
    }
}
