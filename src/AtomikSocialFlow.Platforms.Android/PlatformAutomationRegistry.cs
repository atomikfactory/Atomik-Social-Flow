using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android;

/// <summary>Builds an <see cref="IPlatformAutomationRegistry" /> from every <see cref="IMobilePlatformAutomation" />
/// registered in DI. Unknown platforms (Instagram/TikTok in v1) fail with <see cref="AutomationErrorCodes.PlatformNotRegistered" />
/// rather than throwing, since asking for an unimplemented platform is an expected outcome.</summary>
public sealed class PlatformAutomationRegistry : IPlatformAutomationRegistry
{
    private readonly IReadOnlyDictionary<Platform, IMobilePlatformAutomation> _automations;

    /// <summary>Creates a registry from every registered automation, keyed by <see cref="IMobilePlatformAutomation.Platform" />.</summary>
    public PlatformAutomationRegistry(IEnumerable<IMobilePlatformAutomation> automations)
    {
        ArgumentNullException.ThrowIfNull(automations);
        _automations = automations.ToDictionary(a => a.Platform);
    }

    /// <inheritdoc />
    public Result<IMobilePlatformAutomation> Get(Platform platform) =>
        _automations.TryGetValue(platform, out var automation)
            ? Result<IMobilePlatformAutomation>.Success(automation)
            : Result<IMobilePlatformAutomation>.Failure(
                new Error(AutomationErrorCodes.PlatformNotRegistered, $"No automation is registered for platform '{platform}'."));

    /// <inheritdoc />
    public IReadOnlyList<PlatformCapabilities> All() => _automations.Values.Select(a => a.Capabilities).ToList();
}
