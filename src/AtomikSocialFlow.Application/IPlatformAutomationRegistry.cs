using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

// CA1716: "Get" is the contractual member name per docs/plan/03-domain-and-interfaces.md
// (`IMobilePlatformAutomation Get(Platform p);`); renaming it would break the documented contract.
#pragma warning disable CA1716

/// <summary>Resolves the <see cref="IMobilePlatformAutomation" /> registered for a platform. Returns
/// a <see cref="Result{T}" /> rather than throwing since Instagram/TikTok are reserved but
/// unimplemented in v1 and asking for them is an expected, not exceptional, outcome.</summary>
public interface IPlatformAutomationRegistry
{
    /// <summary>The automation registered for <paramref name="platform" />, or a
    /// <c>PlatformAutomation.NotRegistered</c> error when none is.</summary>
    Result<IMobilePlatformAutomation> Get(Platform platform);

    /// <summary>The capabilities of every registered platform.</summary>
    IReadOnlyList<PlatformCapabilities> All();
}

#pragma warning restore CA1716
