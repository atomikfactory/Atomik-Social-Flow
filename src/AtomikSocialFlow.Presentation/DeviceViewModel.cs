using System.Collections.ObjectModel;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Tracks the connected-device list and exposes the Device panel's display state
/// (AC-D2..AC-D5). Selection rules, in order:
/// <list type="bullet">
/// <item>no device at all: "No device connected";</item>
/// <item>exactly one usable (authorized, online) device: it is selected automatically and bound in
/// <see cref="IDeviceService" />, even when offline or unauthorized entries (typically a stale
/// emulator slot) are listed next to it;</item>
/// <item>several usable devices: the picker is shown; the device already selected, or the one whose
/// serial was persisted as last used, is re-selected automatically when it is still present;</item>
/// <item>only unusable devices: the status explains what to do (authorize, reconnect).</item>
/// </list>
/// <see cref="Devices" /> is updated in place on every refresh so the picker's selection survives
/// (a full clear-and-refill reset the ComboBox every time adb re-scanned a stale emulator port).
/// Choosing a device in the picker (setting <see cref="SelectedDevice" />) binds it exactly like
/// <see cref="SelectDeviceCommand" /> does. The last connected serial is persisted through
/// <see cref="ISettingsStore" />.</summary>
public sealed partial class DeviceViewModel : ObservableObject
{
    private readonly IDeviceService _deviceService;
    private readonly ISettingsStore _settingsStore;
    private readonly IDispatcher _dispatcher;
    private readonly IAdbLocator? _adbLocator;
    private string? _lastSerial;
    private bool _applyingDecision;

    /// <summary>Creates the view model. <paramref name="adbLocator" />, when given, lets the panel
    /// tell "adb is not installed" apart from "no phone attached" (AC-D1).</summary>
    public DeviceViewModel(IDeviceService deviceService, ISettingsStore settingsStore, IDispatcher dispatcher, IAdbLocator? adbLocator = null)
    {
        _deviceService = deviceService;
        _settingsStore = settingsStore;
        _dispatcher = dispatcher;
        _adbLocator = adbLocator;
    }

    /// <summary>True when adb.exe could not be located; the panel then points at Settings instead of
    /// waiting for a device that can never appear.</summary>
    [ObservableProperty]
    private bool _isAdbMissing;

    /// <summary>The locator's message when <see cref="IsAdbMissing" />.</summary>
    [ObservableProperty]
    private string? _adbProblem;

    /// <summary>Every device currently reported by <see cref="IDeviceService" />, usable or not, in
    /// adb's order. Rows are refreshed in place by serial.</summary>
    public ObservableCollection<DeviceInfo> Devices { get; } = [];

    /// <summary>The device the next run is bound to. Set by the picker (two-way) or automatically.</summary>
    [ObservableProperty]
    private DeviceInfo? _selectedDevice;

    [ObservableProperty]
    private string _statusText = "No device connected";

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _showDevicePicker;

    /// <summary>Consumes <see cref="IDeviceService.ObserveDevices" /> until the stream ends or
    /// <paramref name="cancellationToken" /> is cancelled, updating <see cref="Devices" /> and the
    /// display state for every update. UI mutations are marshalled through <see cref="IDispatcher" />.</summary>
    public async Task ObserveAsync(CancellationToken cancellationToken)
    {
        if (_adbLocator is not null)
        {
            var located = _adbLocator.Locate();
            _dispatcher.RunOnUi(() =>
            {
                IsAdbMissing = located.IsFailure;
                AdbProblem = located.IsFailure ? located.Error.Message : null;
                if (located.IsFailure)
                {
                    StatusText = "adb.exe not found — set its path in Settings";
                }
            });
        }

        _lastSerial = await LoadLastSerialAsync(cancellationToken).ConfigureAwait(false);

        await foreach (var devices in _deviceService.ObserveDevices(cancellationToken).ConfigureAwait(false))
        {
            await ApplyAsync(devices, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Binds subsequent runs to <paramref name="device" />; equivalent to choosing it in the
    /// picker (AC-D5).</summary>
    [RelayCommand]
    private async Task SelectDeviceAsync(DeviceInfo device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);

        _dispatcher.RunOnUi(() => SelectedDevice = device);
        if (device.State == DeviceState.Device)
        {
            await PersistLastSerialAsync(device.Serial, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>The picker path has no awaiting caller, so the serial is persisted in the
    /// background; <see cref="PersistLastSerialAsync" /> reports failures through
    /// <see cref="Result{T}" /> rather than exceptions, so nothing is lost by not observing the task.</summary>
    private void PersistInBackground(string serial) => _ = PersistLastSerialAsync(serial, CancellationToken.None);

    /// <summary>Reacts to the picker (or <see cref="SelectDeviceCommand" />) choosing a device: binds
    /// it in the service and updates the status line. Ignored while a refresh is applying its own
    /// decision, and when the ComboBox pushes null because its items were refreshed.</summary>
    partial void OnSelectedDeviceChanged(DeviceInfo? value)
    {
        if (_applyingDecision || value is null)
        {
            return;
        }

        BindSelection(value);
    }

    private async Task ApplyAsync(IReadOnlyList<DeviceInfo> devices, CancellationToken cancellationToken)
    {
        var decision = Decide(devices, SelectedDevice?.Serial ?? _lastSerial);
        _dispatcher.RunOnUi(() => Render(devices, decision));

        if (decision.Selected is { State: DeviceState.Device } selected)
        {
            await PersistLastSerialAsync(selected.Serial, cancellationToken).ConfigureAwait(false);
        }
    }

    private sealed record Decision(DeviceInfo? Selected, bool ShowPicker, string StatusText, bool IsConnected);

    /// <summary>Pure selection policy; see the class summary for the rules.</summary>
    private static Decision Decide(IReadOnlyList<DeviceInfo> devices, string? preferredSerial)
    {
        if (devices.Count == 0)
        {
            return new Decision(null, false, "No device connected", false);
        }

        var usable = devices.Where(d => d.State == DeviceState.Device).ToList();
        if (usable.Count == 0)
        {
            var representative = devices.FirstOrDefault(d => d.State == DeviceState.Unauthorized)
                ?? devices.FirstOrDefault(d => d.State == DeviceState.Offline)
                ?? devices[0];
            var (text, connected) = DeviceDisplay.StatusFor(representative);
            return new Decision(representative, false, text, connected);
        }

        if (usable.Count == 1)
        {
            var (text, connected) = DeviceDisplay.StatusFor(usable[0]);
            return new Decision(usable[0], false, text, connected);
        }

        var preferred = preferredSerial is null ? null : usable.FirstOrDefault(d => string.Equals(d.Serial, preferredSerial, StringComparison.Ordinal));
        if (preferred is not null)
        {
            var (text, connected) = DeviceDisplay.StatusFor(preferred);
            return new Decision(preferred, true, text, connected);
        }

        return new Decision(null, true, $"{usable.Count} devices connected — choose one", false);
    }

    private void Render(IReadOnlyList<DeviceInfo> devices, Decision decision)
    {
        _applyingDecision = true;
        try
        {
            SyncDevices(devices);
            ShowDevicePicker = decision.ShowPicker;
            SelectedDevice = decision.Selected;
            StatusText = decision.StatusText;
            IsConnected = decision.IsConnected;
        }
        finally
        {
            _applyingDecision = false;
        }

        if (decision.Selected is { State: DeviceState.Device } selected)
        {
            _deviceService.SelectDevice(selected.Serial);
            _lastSerial = selected.Serial;
        }
    }

    /// <summary>Brings <see cref="Devices" /> in line with <paramref name="devices" /> with the fewest
    /// collection changes: same serial and same data is left alone (so a bound ComboBox keeps its
    /// selection), changed rows are replaced, missing rows removed, new rows appended.</summary>
    private void SyncDevices(IReadOnlyList<DeviceInfo> devices)
    {
        for (var i = Devices.Count - 1; i >= 0; i--)
        {
            if (!devices.Any(d => string.Equals(d.Serial, Devices[i].Serial, StringComparison.Ordinal)))
            {
                Devices.RemoveAt(i);
            }
        }

        foreach (var device in devices)
        {
            var index = IndexOfSerial(device.Serial);
            if (index < 0)
            {
                Devices.Add(device);
            }
            else if (!Devices[index].Equals(device))
            {
                Devices[index] = device;
            }
        }
    }

    private int IndexOfSerial(string serial)
    {
        for (var i = 0; i < Devices.Count; i++)
        {
            if (string.Equals(Devices[i].Serial, serial, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private void BindSelection(DeviceInfo device)
    {
        var (text, connected) = DeviceDisplay.StatusFor(device);
        StatusText = text;
        IsConnected = connected;

        if (device.State == DeviceState.Device)
        {
            _deviceService.SelectDevice(device.Serial);
            _lastSerial = device.Serial;
            PersistInBackground(device.Serial);
        }
    }

    private async Task<string?> LoadLastSerialAsync(CancellationToken cancellationToken)
    {
        var result = await _settingsStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? result.Value.LastDeviceSerial : null;
    }

    private async Task PersistLastSerialAsync(string serial, CancellationToken cancellationToken)
    {
        var settingsResult = await _settingsStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (settingsResult.IsFailure || string.Equals(settingsResult.Value.LastDeviceSerial, serial, StringComparison.Ordinal))
        {
            return;
        }

        await _settingsStore.SaveAsync(settingsResult.Value with { LastDeviceSerial = serial }, cancellationToken).ConfigureAwait(false);
    }
}
