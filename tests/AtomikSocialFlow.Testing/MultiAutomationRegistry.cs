using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IPlatformAutomationRegistry" /> fake backed by one distinct
/// <see cref="FakePlatformAutomation" /> per platform, so batch tests (docs/plan/09 §5.1/§5.2) can
/// drive YouTube, Instagram and TikTok independently. <see cref="Instagram" />/<see cref="TikTok" />
/// default to the capability shapes recorded by the platform survey (docs/plan/09 §4: caption-only
/// metadata, drafts supported); every property is a mutable <see cref="FakePlatformAutomation" /> a
/// test can further override per scenario, exactly like <c>SingleAutomationRegistry</c>.</summary>
public sealed class MultiAutomationRegistry : IPlatformAutomationRegistry
{
    private static readonly VideoConstraints _instagramVideoConstraints = new(
        AllowedContainers: new[] { "mp4", "mov" },
        MaxDuration: TimeSpan.FromSeconds(90),
        MaxFileSizeBytes: 4_000_000_000,
        MinShortSide: 720,
        PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
        RequireVertical: true);

    private static readonly VideoConstraints _tikTokVideoConstraints = new(
        AllowedContainers: new[] { "mp4", "mov", "webm" },
        MaxDuration: TimeSpan.FromSeconds(600),
        MaxFileSizeBytes: 4_000_000_000,
        MinShortSide: 720,
        PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
        RequireVertical: true);

    private readonly Dictionary<Platform, FakePlatformAutomation> _automations;

    /// <summary>Creates the registry with realistic per-platform defaults.</summary>
    public MultiAutomationRegistry()
    {
        YouTube = new FakePlatformAutomation();

        Instagram = new FakePlatformAutomation
        {
            Platform = Platform.Instagram,
            Capabilities = new PlatformCapabilities(
                Platform.Instagram,
                SupportsMusicSelection: true,
                SupportsAudioMixing: true,
                SupportsTitle: true,
                SupportsDescription: false,
                SupportsDrafts: true,
                SupportsManualReview: true,
                TitleMaxLength: 2200,
                DescriptionMaxLength: 0,
                VideoConstraints: _instagramVideoConstraints),
        };

        TikTok = new FakePlatformAutomation
        {
            Platform = Platform.TikTok,
            Capabilities = new PlatformCapabilities(
                Platform.TikTok,
                SupportsMusicSelection: true,
                SupportsAudioMixing: true,
                SupportsTitle: true,
                SupportsDescription: false,
                SupportsDrafts: true,
                SupportsManualReview: true,
                TitleMaxLength: 4000,
                DescriptionMaxLength: 0,
                VideoConstraints: _tikTokVideoConstraints),
        };

        _automations = new Dictionary<Platform, FakePlatformAutomation>
        {
            [Platform.YouTube] = YouTube,
            [Platform.Instagram] = Instagram,
            [Platform.TikTok] = TikTok,
        };
    }

    /// <summary>The YouTube fake (defaults: <see cref="FakePlatformAutomation" />'s own defaults —
    /// title + description, no drafts unless a test opts in).</summary>
    public FakePlatformAutomation YouTube { get; }

    /// <summary>The Instagram fake (defaults: caption-only metadata, drafts supported).</summary>
    public FakePlatformAutomation Instagram { get; }

    /// <summary>The TikTok fake (defaults: caption-only metadata, drafts supported).</summary>
    public FakePlatformAutomation TikTok { get; }

    /// <inheritdoc />
    public Result<IMobilePlatformAutomation> Get(Platform platform) =>
        _automations.TryGetValue(platform, out var automation)
            ? Result<IMobilePlatformAutomation>.Success(automation)
            : Result<IMobilePlatformAutomation>.Failure(new Error("Platform.NotRegistered", "not registered"));

    /// <inheritdoc />
    public IReadOnlyList<PlatformCapabilities> All() => _automations.Values.Select(a => a.Capabilities).ToList();
}
