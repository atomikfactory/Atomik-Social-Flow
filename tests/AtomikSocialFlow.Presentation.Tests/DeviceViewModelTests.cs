using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class DeviceViewModelTests
{
    private static DeviceViewModel MakeViewModel(out FakeDeviceService deviceService, out FakeSettingsStore settingsStore)
    {
        deviceService = new FakeDeviceService();
        settingsStore = new FakeSettingsStore();
        return new DeviceViewModel(deviceService, settingsStore, new ImmediateDispatcher());
    }

    [Fact]
    public async Task ObserveAsync_NoDevices_ShowsNoDeviceConnected()
    {
        var vm = MakeViewModel(out var deviceService, out _);

        deviceService.PublishDevices([]);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.StatusText.ShouldBe("No device connected");
        vm.IsConnected.ShouldBeFalse();
        vm.ShowDevicePicker.ShouldBeFalse();
    }

    [Fact]
    public async Task ObserveAsync_UnauthorizedDevice_ShowsAuthorizeMessage()
    {
        var vm = MakeViewModel(out var deviceService, out _);

        deviceService.PublishDevices(FakeDevice.Pixel(state: DeviceState.Unauthorized));
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.StatusText.ShouldBe("Authorize USB debugging on the phone");
        vm.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task ObserveAsync_OfflineDevice_ShowsDeviceOffline()
    {
        var vm = MakeViewModel(out var deviceService, out _);

        deviceService.PublishDevices(FakeDevice.Pixel(state: DeviceState.Offline));
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.StatusText.ShouldBe("Device offline");
        vm.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task ObserveAsync_OneAuthorizedDevice_ShowsModelAndroidVersionConnected()
    {
        var vm = MakeViewModel(out var deviceService, out _);

        deviceService.PublishDevices(FakeDevice.Pixel(model: "Pixel 8", androidVersion: "17"));
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.StatusText.ShouldBe("Pixel 8 · Android 17 · Connected");
        vm.IsConnected.ShouldBeTrue();
    }

    [Fact]
    public async Task ObserveAsync_TwoDevices_ShowsPickerPrompt()
    {
        var vm = MakeViewModel(out var deviceService, out _);

        deviceService.PublishDevices(FakeDevice.Pixel(serial: "A"), FakeDevice.Pixel(serial: "B"));
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.StatusText.ShouldBe("2 devices connected — choose one");
        vm.ShowDevicePicker.ShouldBeTrue();
        vm.IsConnected.ShouldBeFalse();
    }

    [Fact]
    public async Task ObserveAsync_OneConnectedDevice_PersistsLastDeviceSerial()
    {
        var vm = MakeViewModel(out var deviceService, out var settingsStore);

        deviceService.PublishDevices(FakeDevice.Pixel(serial: "SERIAL123"));
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        var settings = await settingsStore.LoadAsync(TestContext.Current.CancellationToken);
        settings.Value.LastDeviceSerial.ShouldBe("SERIAL123");
    }

    [Fact]
    public async Task SelectDeviceCommand_WithMultipleDevices_BindsToChosenSerial()
    {
        var vm = MakeViewModel(out var deviceService, out _);
        var deviceA = FakeDevice.Pixel(serial: "A");
        var deviceB = FakeDevice.Pixel(serial: "B", model: "Pixel 11");
        deviceService.PublishDevices(deviceA, deviceB);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);
        vm.ShowDevicePicker.ShouldBeTrue();

        await vm.SelectDeviceCommand.ExecuteAsync(deviceB);

        vm.SelectedDevice.ShouldBe(deviceB);
        // The picker stays available so the user can switch between the two usable devices.
        vm.ShowDevicePicker.ShouldBeTrue();
        vm.IsConnected.ShouldBeTrue();
        vm.StatusText.ShouldBe("Pixel 11 · Android 17 · Connected");
        deviceService.CurrentDevice.ShouldBe(deviceB);
    }

    [Fact]
    public async Task SelectedDevice_SetByThePicker_BindsAndConnectsLikeTheCommand()
    {
        // The ComboBox's two-way binding only sets SelectedDevice; that alone must connect.
        var vm = MakeViewModel(out var deviceService, out var settingsStore);
        var deviceA = FakeDevice.Pixel(serial: "A");
        var deviceB = FakeDevice.Pixel(serial: "B", model: "Pixel 11");
        deviceService.PublishDevices(deviceA, deviceB);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);
        vm.IsConnected.ShouldBeFalse();

        vm.SelectedDevice = deviceB;

        vm.IsConnected.ShouldBeTrue();
        vm.StatusText.ShouldBe("Pixel 11 · Android 17 · Connected");
        deviceService.CurrentDevice.ShouldBe(deviceB);
        var settings = await settingsStore.LoadAsync(TestContext.Current.CancellationToken);
        settings.Value.LastDeviceSerial.ShouldBe("B");
    }

    [Fact]
    public async Task ObserveAsync_AuthorizedPhoneNextToOfflineEmulator_AutoSelectsThePhone()
    {
        // The situation seen on the first end-user install: adb lists a stale "emulator-5562 offline"
        // slot next to the phone. That must not turn into a picker with blank rows.
        var vm = MakeViewModel(out var deviceService, out _);
        var phone = FakeDevice.Pixel(serial: "ABCDEF01234567");
        var emulator = new DeviceInfo("emulator-5562", null, null, null, null, DeviceState.Offline, "2");

        deviceService.PublishDevices(phone, emulator);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.ShowDevicePicker.ShouldBeFalse();
        vm.SelectedDevice.ShouldBe(phone);
        vm.IsConnected.ShouldBeTrue();
        vm.StatusText.ShouldBe("Pixel 8 · Android 17 · Connected");
        deviceService.CurrentDevice.ShouldBe(phone);
        vm.Devices.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ObserveAsync_SingleDevice_BindsItInTheService()
    {
        var vm = MakeViewModel(out var deviceService, out _);
        var phone = FakeDevice.Pixel();

        deviceService.PublishDevices(phone);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        deviceService.CurrentDevice.ShouldBe(phone);
    }

    [Fact]
    public async Task ObserveAsync_TwoUsableDevicesAndPersistedLastSerial_ReselectsTheLastUsedOne()
    {
        var vm = MakeViewModel(out var deviceService, out var settingsStore);
        var initial = await settingsStore.LoadAsync(TestContext.Current.CancellationToken);
        await settingsStore.SaveAsync(initial.Value with { LastDeviceSerial = "B" }, TestContext.Current.CancellationToken);
        var deviceA = FakeDevice.Pixel(serial: "A");
        var deviceB = FakeDevice.Pixel(serial: "B", model: "Pixel 11");

        deviceService.PublishDevices(deviceA, deviceB);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.ShowDevicePicker.ShouldBeTrue();
        vm.SelectedDevice.ShouldBe(deviceB);
        vm.IsConnected.ShouldBeTrue();
        deviceService.CurrentDevice.ShouldBe(deviceB);
    }

    [Fact]
    public async Task ObserveAsync_RefreshWithSameDevices_KeepsSelectionAndRows()
    {
        // adb re-scans stale emulator ports every few seconds; each refresh used to clear the list
        // (and with it the ComboBox selection), which the user saw as "blinking".
        var vm = MakeViewModel(out var deviceService, out _);
        var deviceA = FakeDevice.Pixel(serial: "A");
        var deviceB = FakeDevice.Pixel(serial: "B", model: "Pixel 11");
        var rowChanges = 0;
        vm.Devices.CollectionChanged += (_, _) => rowChanges++;

        deviceService.PublishDevices(deviceA, deviceB);
        var observe = vm.ObserveAsync(TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        vm.SelectedDevice = deviceB;
        var changesAfterFirstList = rowChanges;

        deviceService.PublishDevices(deviceA, deviceB);
        deviceService.Complete();
        await observe;

        rowChanges.ShouldBe(changesAfterFirstList, "an identical refresh must not touch the rows");
        vm.SelectedDevice.ShouldBe(deviceB);
        vm.IsConnected.ShouldBeTrue();
        vm.Devices.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ObserveAsync_OnlyUnusableDevices_PrefersTheUnauthorizedExplanation()
    {
        var vm = MakeViewModel(out var deviceService, out _);
        var offline = new DeviceInfo("emulator-5562", null, null, null, null, DeviceState.Offline, "2");
        var unauthorized = FakeDevice.Pixel(state: DeviceState.Unauthorized);

        deviceService.PublishDevices(offline, unauthorized);
        deviceService.Complete();
        await vm.ObserveAsync(TestContext.Current.CancellationToken);

        vm.StatusText.ShouldBe("Authorize USB debugging on the phone");
        vm.IsConnected.ShouldBeFalse();
        vm.ShowDevicePicker.ShouldBeFalse();
    }
}

public sealed class DeviceDisplayTests
{
    [Fact]
    public void Describe_DeviceWithModel_ShowsModelSerialAndState() =>
        DeviceDisplay.Describe(FakeDevice.Pixel(serial: "3C02")).ShouldBe("Pixel 8 · 3C02 · Connected");

    [Fact]
    public void Describe_OfflineEmulatorWithoutModel_ShowsSerialAndState() =>
        DeviceDisplay.Describe(new DeviceInfo("emulator-5562", null, null, null, null, DeviceState.Offline, null))
            .ShouldBe("emulator-5562 · Offline");

    [Fact]
    public void Describe_UnauthorizedDevice_TellsTheUserWhatToDo() =>
        DeviceDisplay.Describe(FakeDevice.Pixel(serial: "S", state: DeviceState.Unauthorized))
            .ShouldBe("Pixel 8 · S · Authorize USB debugging");
}
