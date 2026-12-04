using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Locating;
using AtomikSocialFlow.Platforms.Android;
using AtomikSocialFlow.Platforms.Android.YouTube;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Hardware.Tests;

/// <summary>
/// Regression for the Pixel 11 run of 2026-09-23: <c>adb push</c> kept the PC file's week-old mtime, MediaStore
/// copied it into <c>date_modified</c>, and YouTube's "Recents" grid sorted the video below every newer photo,
/// out of reach of the picker's three scrolls. Transfers a backdated copy of <c>ASF_HARDWARE_VIDEO</c>, opens
/// YouTube's gallery and checks the thumbnail is on the first screen. Uses the production draft policy (stop,
/// never discard), so it is safe on a personal phone; it backs out to Home and deletes the clip afterwards.
/// </summary>
[Trait("Category", "Hardware")]
// One shared collection: every class drives the same phone, so they must never run in parallel.
[Collection("Phone")]
public sealed class GalleryOrderHardwareTests
{
    private const string SkipReason = "Set ASF_HARDWARE=1 and ASF_HARDWARE_VIDEO=<mp4 path> with an unlocked device attached.";

    private static bool Enabled =>
        Environment.GetEnvironmentVariable("ASF_HARDWARE") == "1"
        && File.Exists(Environment.GetEnvironmentVariable("ASF_HARDWARE_VIDEO"));

    [Fact]
    public async Task TransferAsync_VideoRenderedDaysAgo_ShowsOnTheFirstScreenOfYouTubesGallery()
    {
        if (!Enabled)
        {
            Assert.Skip(SkipReason);
            return;
        }

        var ct = new CancellationTokenSource(TimeSpan.FromMinutes(3)).Token;
        var client = new AdbClient(new AdbLocator(), new SystemClock(), NullLogger<AdbClient>.Instance, NullLoggerFactory.Instance);
        var serial = await ResolveSerialAsync(client, ct);
        var device = await client.GetDeviceInfoAsync(serial, ct);
        device.IsSuccess.ShouldBeTrue(device.IsFailure ? device.Error.ToString() : string.Empty);

        var remoteName = "asf-gallery-order-" + Guid.NewGuid().ToString("N")[..8] + ".mp4";
        var localCopy = Path.Combine(Path.GetTempPath(), remoteName);
        File.Copy(Environment.GetEnvironmentVariable("ASF_HARDWARE_VIDEO")!, localCopy);
        File.SetLastWriteTimeUtc(localCopy, DateTime.UtcNow.AddDays(-7));
        var asset = new VideoAsset(localCopy, remoteName, new FileInfo(localCopy).Length, TimeSpan.FromSeconds(6), 1080, 1920, "mp4");

        var automation = BuildAutomation(client);
        try
        {
            var transfer = await new AdbVideoTransferService(client, new SystemClock()).TransferAsync(device.Value, asset, remoteName, null, ct);
            transfer.IsSuccess.ShouldBeTrue(transfer.IsFailure ? transfer.Error.ToString() : string.Empty);

            var session = await automation.OpenAppAsync(device.Value, ct);
            session.IsSuccess.ShouldBeTrue(session.IsFailure ? session.Error.ToString() : string.Empty);
            var creator = await automation.OpenCreatorAsync(session.Value, transfer.Value, ct);
            creator.IsSuccess.ShouldBeTrue(creator.IsFailure ? creator.Error.ToString() : string.Empty);

            var dump = await client.DumpUiHierarchyAsync(serial, ct);
            dump.IsSuccess.ShouldBeTrue(dump.IsFailure ? dump.Error.ToString() : string.Empty);
            var visible = string.Join(", ", dump.Value.AllNodes().Select(n => n.ContentDescription).Where(d => !string.IsNullOrEmpty(d)));
            dump.Value.FindByContentDescription(remoteName).ShouldNotBeNull($"'{remoteName}' is not on the gallery's first screen; visible: {visible}");
        }
        finally
        {
            // Best effort: leave YouTube on Home and remove the clip (a scan of a missing file drops its MediaStore row).
            await automation.OpenAppAsync(device.Value, CancellationToken.None);
            var remotePath = TransferVideoUseCase.RemoteDirectory + remoteName;
            await client.ExecuteShellAsync(serial, ShellCommand.FromArguments("rm", "-f", remotePath), null, CancellationToken.None);
            await client.ExecuteShellAsync(
                serial,
                ShellCommand.FromArguments(
                    "content", "call", "--uri", "content://media/external/file", "--method", "scan_file",
                    "--arg", remotePath.Replace("/sdcard/", "/storage/emulated/0/", StringComparison.Ordinal)),
                null,
                CancellationToken.None);
            File.Delete(localCopy);
        }
    }

    private static YouTubeAndroidAutomation BuildAutomation(AdbClient client)
    {
        var catalog = new YouTubeSelectorCatalog(YouTubeSelectorCatalogLoader.Load().Value);
        var uiDriverFactory = new UiDriverFactory(client, new SystemClock(), NullLoggerFactory.Instance);
        // Production default: a draft prompt stops the test instead of discarding the phone owner's work.
        var options = new AndroidAutomationOptions();
        return new YouTubeAndroidAutomation(
            uiDriverFactory,
            catalog,
            new CreateButtonEntryStrategy(options),
            new YouTubeMusicMatcher(),
            new YouTubeAudioMixer(),
            NullLogger<YouTubeAndroidAutomation>.Instance,
            options);
    }

    private static async Task<string> ResolveSerialAsync(AdbClient client, CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable("ASF_HARDWARE_SERIAL") is { Length: > 0 } configured)
        {
            return configured;
        }

        var devices = await client.ListDevicesAsync(ct);
        devices.IsSuccess.ShouldBeTrue();
        var authorized = devices.Value.FirstOrDefault(d => d.State == DeviceState.Device);
        authorized.ShouldNotBeNull("No authorized device attached.");
        return authorized.Serial;
    }
}
