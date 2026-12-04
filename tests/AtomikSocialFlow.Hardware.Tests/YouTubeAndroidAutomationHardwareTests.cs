using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.Adb.Locating;
using AtomikSocialFlow.Platforms.Android;
using AtomikSocialFlow.Platforms.Android.YouTube;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Hardware.Tests;

/// <summary>
/// Exercises <see cref="YouTubeAndroidAutomation" /> against a real attached device, read-only or
/// recovery-only: <see cref="DetectCurrentScreenAsync_OnLiveDevice_ReturnsAKnownScreenWithoutTappingAnything" />
/// only dumps and reads (never taps), and <see cref="OpenAppAsync_FromWhateverScreenIsShowing_ReachesHome" />
/// only navigates via Back/relaunch — neither ever resolves a forbidden selector for anything but
/// detection, and neither runs the rest of the "prepare a Short" flow (that is the orchestrator's
/// end-to-end hardware run, not this agent's). Skipped unless <c>ASF_HARDWARE=1</c> is set and a
/// device answers.
/// </summary>
[Trait("Category", "Hardware")]
// One shared collection: every class drives the same phone, so they must never run in parallel.
[Collection("Phone")]
public sealed class YouTubeAndroidAutomationHardwareTests : IAsyncLifetime
{
    private AdbClient? _client;
    private string? _serial;

    public async ValueTask InitializeAsync()
    {
        if (!HardwareEnabled)
        {
            return;
        }

        var client = new AdbClient(new AdbLocator(), new SystemClock(), NullLogger<AdbClient>.Instance, NullLoggerFactory.Instance);
        var devices = await client.ListDevicesAsync(CancellationToken.None);
        var authorized = devices.IsSuccess ? devices.Value.FirstOrDefault(d => d.State == DeviceState.Device) : null;

        _client = client;
        _serial = Environment.GetEnvironmentVariable("ASF_HARDWARE_SERIAL") is { Length: > 0 } configured
            ? configured
            : authorized?.Serial;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private static bool HardwareEnabled => Environment.GetEnvironmentVariable("ASF_HARDWARE") == "1";

    private (YouTubeAndroidAutomation Automation, string Serial)? RequireDevice()
    {
        if (!HardwareEnabled || _client is null || string.IsNullOrEmpty(_serial))
        {
            return null;
        }

        var catalog = new YouTubeSelectorCatalog(YouTubeSelectorCatalogLoader.Load().Value);
        var uiDriverFactory = new UiDriverFactory(_client, new SystemClock(), NullLoggerFactory.Instance);
        // Whatever the creator is showing on a test phone (a "Discard edits?" sheet, a draft prompt) is the
        // leftover of an earlier test run, so discarding it is the right call here; the production default
        // is to stop and ask the user (see YouTubeAndroidAutomationTests for both behaviours).
        var options = new AndroidAutomationOptions { DiscardExistingDraftOnEntry = true };
        var automation = new YouTubeAndroidAutomation(
            uiDriverFactory,
            catalog,
            new CreateButtonEntryStrategy(options),
            new YouTubeMusicMatcher(),
            new YouTubeAudioMixer(),
            NullLogger<YouTubeAndroidAutomation>.Instance,
            options);
        return (automation, _serial);
    }

    [Fact]
    public async Task DetectCurrentScreenAsync_OnLiveDevice_ReturnsAKnownScreenWithoutTappingAnything()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var session = new PlatformSession(device.Serial, Platform.YouTube);
        var result = await device.Automation.DetectCurrentScreenAsync(session, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Name.ShouldNotBe("Unknown");
        result.Value.Confidence.ShouldBeGreaterThanOrEqualTo(0.5);
    }

    [Fact]
    public async Task OpenAppAsync_FromWhateverScreenIsShowing_ReachesHome()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var deviceInfoResult = await new AdbClient(new AdbLocator(), new SystemClock(), NullLogger<AdbClient>.Instance, NullLoggerFactory.Instance)
            .GetDeviceInfoAsync(device.Serial, CancellationToken.None);
        deviceInfoResult.IsSuccess.ShouldBeTrue();

        var result = await device.Automation.OpenAppAsync(deviceInfoResult.Value, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        result.Value.Platform.ShouldBe(Platform.YouTube);

        var confirmHome = await device.Automation.DetectCurrentScreenAsync(result.Value, CancellationToken.None);
        confirmHome.IsSuccess.ShouldBeTrue();
        confirmHome.Value.Name.ShouldBe(YouTubeSelectors.Screens.Home);
    }
}
