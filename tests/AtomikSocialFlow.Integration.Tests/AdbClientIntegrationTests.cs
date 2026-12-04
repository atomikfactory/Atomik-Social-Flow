using System.Diagnostics;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.Adb.Execution;
using AtomikSocialFlow.Infrastructure.Adb.Locating;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Integration.Tests;

/// <summary>Runs the real <c>adb.exe</c> installed on this machine (no fake device required). Every
/// test skips when no adb.exe can be located, so the suite still passes in a CI image without the
/// Android SDK installed.</summary>
public sealed class AdbClientIntegrationTests
{
    private static Result<string> LocateRealAdb() => new AdbLocator().Locate();

    [Fact]
    public async Task AdbVersion_RunsAndParsesVersionBanner()
    {
        var located = LocateRealAdb();
        if (located.IsFailure)
        {
            Assert.Skip("No adb.exe is installed/discoverable on this machine.");
            return;
        }

        var runner = new AdbProcessRunner(NullLogger<AdbProcessRunner>.Instance);

        var result = await runner.RunAsync(located.Value, ["version"], TimeSpan.FromSeconds(10), null, null, CancellationToken.None);

        result.Succeeded.ShouldBeTrue();
        result.StdOut.ShouldContain("Android Debug Bridge version");
    }

    [Fact]
    public async Task ListDevicesAsync_RealAdb_DoesNotThrowRegardlessOfAttachedDevices()
    {
        var located = LocateRealAdb();
        if (located.IsFailure)
        {
            Assert.Skip("No adb.exe is installed/discoverable on this machine.");
            return;
        }

        var client = new AdbClient(new AdbLocator(), new SystemClock(), NullLogger<AdbClient>.Instance, NullLoggerFactory.Instance);

        var result = await client.ListDevicesAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldNotBeNull();
    }

    [Fact]
    public async Task RunAsync_WaitForDeviceOnFakeSerial_TimesOutAndKillsProcess()
    {
        var located = LocateRealAdb();
        if (located.IsFailure)
        {
            Assert.Skip("No adb.exe is installed/discoverable on this machine.");
            return;
        }

        var runner = new AdbProcessRunner(NullLogger<AdbProcessRunner>.Instance);
        var stopwatch = Stopwatch.StartNew();

        var result = await runner.RunAsync(
            located.Value, ["-s", "NOPE-0000", "wait-for-device"], TimeSpan.FromSeconds(1), null, null, CancellationToken.None);

        stopwatch.Stop();
        result.TimedOut.ShouldBeTrue();
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(10));
    }
}
