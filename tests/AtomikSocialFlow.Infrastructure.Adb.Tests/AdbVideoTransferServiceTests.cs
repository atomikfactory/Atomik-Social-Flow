using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class AdbVideoTransferServiceTests
{
    private static readonly DeviceInfo _device = new("SERIAL1", "Pixel 8", "Google", "17", 37, DeviceState.Device, "1");

    private static VideoAsset CreateVideo() => new(
        filePath: @"C:\videos\clip.mp4",
        fileName: "clip.mp4",
        sizeBytes: 5250019,
        duration: TimeSpan.FromSeconds(12),
        width: 1080,
        height: 1920,
        container: "mp4");

    [Fact]
    public async Task TransferAsync_HappyPath_CreatesDirectoryPushesScansQueriesAndBuildsReference()
    {
        var client = new FakeAdbClient { Serial = _device.Serial };
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            if (text.StartsWith("stat", StringComparison.Ordinal))
            {
                return new ShellResult(0, "5250019\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("content query", StringComparison.Ordinal))
            {
                return new ShellResult(0, "Row: 0 _id=1000028976, _display_name=clip.mp4, _size=5250019\n", string.Empty, TimeSpan.Zero);
            }

            return new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        };
        var service = new AdbVideoTransferService(client, new FakeClock());

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var reference = result.Value;
        reference.RemotePath.ShouldBe(TransferVideoUseCase.RemoteDirectory + "clip.mp4");
        reference.MediaStoreId.ShouldBe("1000028976");
        reference.ContentUri.ShouldBe("content://media/external/video/media/1000028976");
        reference.SizeBytes.ShouldBe(5250019L);

        client.CallLog.ShouldContain(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync) && c.Detail.StartsWith("mkdir", StringComparison.Ordinal));
        client.CallLog.ShouldContain(c => c.Operation == nameof(IAdbClient.PushFileAsync));
    }

    [Fact]
    public async Task TransferAsync_TouchesPushedFileBeforeScanning_SoGalleriesListItAsNewest()
    {
        // adb push keeps the PC file's mtime, which MediaStore copies into date_modified; YouTube's "Recents"
        // grid sorts by it, so a video rendered days ago landed below every newer photo (Pixel 11 run,
        // 2026-09-23). The touch must happen before scan_file, which is when MediaStore reads the mtime.
        var client = new FakeAdbClient { Serial = _device.Serial };
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            if (text.StartsWith("stat", StringComparison.Ordinal))
            {
                return new ShellResult(0, "5250019\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("content query", StringComparison.Ordinal))
            {
                return new ShellResult(0, "Row: 0 _id=42, _display_name=clip.mp4, _size=5250019\n", string.Empty, TimeSpan.Zero);
            }

            return new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        };
        var service = new AdbVideoTransferService(client, new FakeClock());

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        var log = client.CallLog;
        var push = log.FindIndex(c => c.Operation == nameof(IAdbClient.PushFileAsync));
        var touch = log.FindIndex(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync)
            && c.Detail == "touch " + TransferVideoUseCase.RemoteDirectory + "clip.mp4");
        var scan = log.FindIndex(c => c.Operation == nameof(IAdbClient.ExecuteShellAsync) && c.Detail.Contains("scan_file", StringComparison.Ordinal));
        touch.ShouldBeGreaterThan(push);
        scan.ShouldBeGreaterThan(touch);
    }

    [Fact]
    public async Task TransferAsync_TouchTransportFails_PropagatesError()
    {
        var client = new FakeAdbClient();
        client.ShellResponder = command =>
            command.ToString().StartsWith("stat", StringComparison.Ordinal)
                ? new ShellResult(0, "5250019\n", string.Empty, TimeSpan.Zero)
                : new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        // Shell calls in order: 1 mkdir, 2 stat, 3 touch (a name without the _<8 hex> suffix skips stale-copy cleanup).
        client.FailAtOccurrence(nameof(IAdbClient.ExecuteShellAsync), 3, new Error(AdbErrorCodes.DeviceLost, "gone"));
        var service = new AdbVideoTransferService(client, new FakeClock());

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.DeviceLost);
        client.CallLog.ShouldContain(c => c.Detail.StartsWith("touch", StringComparison.Ordinal));
        client.CallLog.ShouldNotContain(c => c.Detail.Contains("scan_file", StringComparison.Ordinal));
    }

    [Fact]
    public async Task TransferAsync_PushFails_PropagatesError()
    {
        var client = new FakeAdbClient();
        client.FailNext(nameof(IAdbClient.PushFileAsync), new Error(AdbErrorCodes.DeviceLost, "gone"));
        var service = new AdbVideoTransferService(client, new FakeClock());

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.DeviceLost);
    }

    [Fact]
    public async Task TransferAsync_StatFailsButLsSucceeds_UsesLsSize()
    {
        var client = new FakeAdbClient();
        var call = 0;
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            if (text.StartsWith("stat", StringComparison.Ordinal))
            {
                return new ShellResult(1, string.Empty, "stat: not found", TimeSpan.Zero);
            }

            if (text.StartsWith("ls -l ", StringComparison.Ordinal))
            {
                call++;
                return new ShellResult(0, "-rw-rw---- 1 root sdcard_rw 5250019 2024-01-01 12:00 clip.mp4\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("content query", StringComparison.Ordinal))
            {
                return new ShellResult(0, "Row: 0 _id=42, _display_name=clip.mp4, _size=5250019\n", string.Empty, TimeSpan.Zero);
            }

            return new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        };
        var service = new AdbVideoTransferService(client, new FakeClock());

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.SizeBytes.ShouldBe(5250019L);
        call.ShouldBe(1);
    }

    [Fact]
    public async Task TransferAsync_MediaStoreQueryEmptyThenFound_RetriesUsingClockDelay()
    {
        var client = new FakeAdbClient();
        var queryCalls = 0;
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            if (text.StartsWith("stat", StringComparison.Ordinal))
            {
                return new ShellResult(0, "5250019\n", string.Empty, TimeSpan.Zero);
            }

            if (text.StartsWith("content query", StringComparison.Ordinal))
            {
                queryCalls++;
                return queryCalls < 2
                    ? new ShellResult(0, "No result found.\n", string.Empty, TimeSpan.Zero)
                    : new ShellResult(0, "Row: 0 _id=42, _display_name=clip.mp4, _size=5250019\n", string.Empty, TimeSpan.Zero);
            }

            return new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero);
        };
        var clock = new FakeClock();
        var service = new AdbVideoTransferService(client, clock);

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        queryCalls.ShouldBe(2);
        clock.Delays.Count.ShouldBe(1);
    }

    [Fact]
    public async Task TransferAsync_MediaStoreNeverFindsRow_ReturnsCommandFailedAfterRetries()
    {
        var client = new FakeAdbClient();
        client.ShellResponder = command =>
        {
            var text = command.ToString();
            if (text.StartsWith("stat", StringComparison.Ordinal))
            {
                return new ShellResult(0, "5250019\n", string.Empty, TimeSpan.Zero);
            }

            return new ShellResult(0, "No result found.\n", string.Empty, TimeSpan.Zero);
        };
        var service = new AdbVideoTransferService(client, new FakeClock());

        var result = await service.TransferAsync(_device, CreateVideo(), "clip.mp4", null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AdbErrorCodes.CommandFailed);
    }
}
