using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Locating;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Hardware.Tests;

/// <summary>
/// Exercises <see cref="AdbClient" /> against a real attached device. Skipped unless <c>ASF_HARDWARE=1</c>
/// is set and a device answers; never touches any path under <c>/sdcard/Movies/AtomikSocialFlow/</c>
/// other than files this suite creates itself (named <c>asf-hwtest-*</c>), and never launches or
/// interacts with any app (that is Agent A4's territory).
/// </summary>
[Trait("Category", "Hardware")]
// One shared collection: every class drives the same phone, so they must never run in parallel.
[Collection("Phone")]
public sealed class AdbHardwareTests : IAsyncLifetime
{
    private const string RemoteDirectory = "/sdcard/Movies/AtomikSocialFlow/";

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

    private (AdbClient Client, string Serial)? RequireDevice()
    {
        if (!HardwareEnabled || _client is null || string.IsNullOrEmpty(_serial))
        {
            return null;
        }

        return (_client, _serial);
    }

    [Fact]
    public async Task DeviceDiscovery_ReportsPixelModelAndAndroidVersion()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var result = await device.Client.GetDeviceInfoAsync(device.Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Model.ShouldNotBeNullOrWhiteSpace();
        result.Value.Model.ShouldContain("Pixel");
        result.Value.AndroidVersion.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task PushPullDelete_RoundTripsA1MegabyteFile()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var fileName = $"asf-hwtest-{Guid.NewGuid():N}.bin";
        var localSource = Path.Combine(Path.GetTempPath(), fileName);
        var localDestination = Path.Combine(Path.GetTempPath(), "roundtrip-" + fileName);
        var remotePath = RemoteDirectory + fileName;

        try
        {
            var payload = new byte[1024 * 1024];
            Random.Shared.NextBytes(payload);
            await File.WriteAllBytesAsync(localSource, payload, CancellationToken.None);

            var mkdir = await device.Client.ExecuteShellAsync(device.Serial, ShellCommand.FromArguments("mkdir", "-p", RemoteDirectory), null, CancellationToken.None);
            mkdir.IsSuccess.ShouldBeTrue();

            var push = await device.Client.PushFileAsync(device.Serial, localSource, remotePath, null, null, CancellationToken.None);
            push.IsSuccess.ShouldBeTrue();

            var stat = await device.Client.ExecuteShellAsync(device.Serial, ShellCommand.FromArguments("stat", "-c", "%s", remotePath), null, CancellationToken.None);
            stat.IsSuccess.ShouldBeTrue();
            long.Parse(stat.Value.StdOut.Trim(), System.Globalization.CultureInfo.InvariantCulture).ShouldBe((long)payload.Length);

            var pull = await device.Client.PullFileAsync(device.Serial, remotePath, localDestination, null, CancellationToken.None);
            pull.IsSuccess.ShouldBeTrue();

            var pulledBytes = await File.ReadAllBytesAsync(localDestination, CancellationToken.None);
            pulledBytes.ShouldBe(payload);
        }
        finally
        {
            await device.Client.ExecuteShellAsync(device.Serial, ShellCommand.FromArguments("rm", "-f", remotePath), null, CancellationToken.None);
            if (File.Exists(localSource))
            {
                File.Delete(localSource);
            }

            if (File.Exists(localDestination))
            {
                File.Delete(localDestination);
            }
        }
    }

    [Fact]
    public async Task TakeScreenshotAsync_ReturnsPngMagicBytes()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var result = await device.Client.TakeScreenshotAsync(device.Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var png = result.Value.Png.Span;
        png.Length.ShouldBeGreaterThan(8);
        png[..8].ToArray().ShouldBe([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
    }

    [Fact]
    public async Task DumpUiHierarchyAsync_ParsesMoreThanTenNodes()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var result = await device.Client.DumpUiHierarchyAsync(device.Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.AllNodes().Count().ShouldBeGreaterThan(10);
    }

    [Fact]
    public async Task GetCurrentActivityAsync_ReturnsNonEmptyComponent()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        var result = await device.Client.GetCurrentActivityAsync(device.Serial, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task ExecuteShellAsync_EchoRoundTripOfNastyString_SurvivesShellMetacharacters()
    {
        if (RequireDevice() is not { } device)
        {
            Assert.Skip("Set ASF_HARDWARE=1 with a device attached to run hardware tests.");
            return;
        }

        const string nasty = "a b'c\"d$e&f;g";

        var result = await device.Client.ExecuteShellAsync(device.Serial, ShellCommand.FromArguments("echo", nasty), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.StdOut.Trim().ShouldBe(nasty);
    }
}
