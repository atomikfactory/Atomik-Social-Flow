using System.Runtime.CompilerServices;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class AdbDeviceServiceTests
{
    [Fact]
    public async Task ObserveDevices_AuthorizedDevice_EnrichesWithGetDeviceInfo()
    {
        var fakeClient = new FakeAdbClient { Devices = [new AdbDevice("SERIAL1", DeviceState.Device, null, null, null, "1")] };
        var service = new AdbDeviceService(fakeClient);

        var first = await FirstAsync(service.ObserveDevices(CancellationToken.None));

        first.Count.ShouldBe(1);
        first[0].Serial.ShouldBe("SERIAL1");
        first[0].Model.ShouldBe("Pixel 8");
        first[0].State.ShouldBe(DeviceState.Device);
        fakeClient.CallLog.ShouldContain(c => c.Operation == nameof(IAdbClient.GetDeviceInfoAsync));
    }

    [Fact]
    public async Task ObserveDevices_UnauthorizedDevice_DoesNotEnrichWithGetDeviceInfo()
    {
        var fakeClient = new FakeAdbClient { Devices = [new AdbDevice("SERIAL1", DeviceState.Unauthorized, null, null, null, "1")] };
        var service = new AdbDeviceService(fakeClient);

        var first = await FirstAsync(service.ObserveDevices(CancellationToken.None));

        first[0].State.ShouldBe(DeviceState.Unauthorized);
        fakeClient.CallLog.ShouldNotContain(c => c.Operation == nameof(IAdbClient.GetDeviceInfoAsync));
    }

    [Fact]
    public async Task ObserveDevices_IdenticalConsecutiveLists_EmitsOnlyOnce()
    {
        var client = new RepeatingAdbClient(new AdbDevice("SERIAL1", DeviceState.Device, null, "Pixel 8", null, "1"), emitCount: 3);
        var service = new AdbDeviceService(client);

        var results = await ToListAsync(service.ObserveDevices(CancellationToken.None));

        results.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData("    mKeyguardShowing=false\n  KeyguardShowing=true\n", true)]
    [InlineData("    mShowingLockscreen=true mShowingDream=false\n", true)]
    [InlineData("    mDreamingLockscreen=true\n", true)]
    [InlineData("    KeyguardShowing=false\n    mShowingLockscreen=false\n", false)]
    public async Task IsLockedAsync_ReadsTheKeyguardStateFromDumpsysWindow(string dumpsysWindow, bool expected)
    {
        var fakeClient = new FakeAdbClient
        {
            ShellResponder = command => new ShellResult(0, command.ToString() == "dumpsys window" ? dumpsysWindow : string.Empty, string.Empty, TimeSpan.Zero),
        };
        var service = new AdbDeviceService(fakeClient);

        var result = await service.IsLockedAsync("SERIAL1", CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(expected);
    }

    [Fact]
    public async Task IsLockedAsync_ShellFails_ReportsTheFailure()
    {
        var fakeClient = new FakeAdbClient();
        fakeClient.FailNext(nameof(IAdbClient.ExecuteShellAsync), new Error("Adb.DeviceLost", "device offline"));
        var service = new AdbDeviceService(fakeClient);

        var result = await service.IsLockedAsync("SERIAL1", CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Adb.DeviceLost");
    }

    private static async Task<IReadOnlyList<DeviceInfo>> FirstAsync(IAsyncEnumerable<IReadOnlyList<DeviceInfo>> source)
    {
        await foreach (var item in source)
        {
            return item;
        }

        throw new InvalidOperationException("The sequence was empty.");
    }

    private static async Task<List<IReadOnlyList<DeviceInfo>>> ToListAsync(IAsyncEnumerable<IReadOnlyList<DeviceInfo>> source)
    {
        var list = new List<IReadOnlyList<DeviceInfo>>();
        await foreach (var item in source)
        {
            list.Add(item);
        }

        return list;
    }

    [Fact]
    public async Task GetInfoAsync_Success_CachesResultForSelectDevice()
    {
        var fakeClient = new FakeAdbClient();
        var service = new AdbDeviceService(fakeClient);

        var info = await service.GetInfoAsync("SERIAL1", CancellationToken.None);
        info.IsSuccess.ShouldBeTrue();

        var selected = service.SelectDevice("SERIAL1");
        selected.IsSuccess.ShouldBeTrue();
        service.CurrentDevice.ShouldBe(selected.Value);
    }

    [Fact]
    public void SelectDevice_UnknownSerial_ReturnsDeviceNotFound()
    {
        var service = new AdbDeviceService(new FakeAdbClient());

        var result = service.SelectDevice("NEVER-SEEN");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Device.NotFound");
    }

    /// <summary>A minimal <see cref="IAdbClient" /> stub that streams the same device list several
    /// times via <see cref="TrackDevicesAsync" />, used only to prove <see cref="AdbDeviceService" />
    /// suppresses duplicate emissions (something <see cref="FakeAdbClient" />, which yields once, cannot
    /// exercise).</summary>
    private sealed class RepeatingAdbClient(AdbDevice device, int emitCount) : IAdbClient
    {
        public Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<AdbDevice>>.Success([device]));

        public async IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
        {
            for (var i = 0; i < emitCount; i++)
            {
                yield return new[] { device };
            }

            await Task.CompletedTask.ConfigureAwait(false);
        }

        public Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken cancellationToken) =>
            Task.FromResult(Result<DeviceInfo>.Success(new DeviceInfo(serial, "Pixel 8", "Google", "17", 37, DeviceState.Device, "1")));

        public Task<Result<ShellResult>> ExecuteShellAsync(string serial, ShellCommand command, AdbOptions? options, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<PushResult>> PushFileAsync(string serial, string localPath, string remotePath, IProgress<Application.TransferProgress>? progress, AdbOptions? options, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? options, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(string serial, CancellationToken cancellationToken) =>
            Task.FromResult(Result<RawScreenshot>.Failure(new Error("Adb.NoScreenshot", "not needed here")));

        public Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> SendTapAsync(string serial, UiPoint point, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> SendSwipeAsync(string serial, UiPoint startPoint, UiPoint endPoint, TimeSpan duration, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> SendTextAsync(string serial, string text, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result> PressKeyCombinationAsync(string serial, IReadOnlyList<AndroidKey> keys, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }
}
