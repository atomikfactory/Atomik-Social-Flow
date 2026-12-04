using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Presentation;

/// <summary>Display strings for a <see cref="DeviceInfo" />, shared by the Device panel status line
/// and the device picker rows so the UI never shows a blank entry (the <c>track-devices</c> stream
/// carries no model name until the device has been queried, and offline/unauthorized devices never
/// get one).</summary>
public static class DeviceDisplay
{
    /// <summary>One row of the device picker: model (or serial when unknown), serial, and state,
    /// e.g. "Pixel 8 · ABCDEF01234567 · Connected" or "emulator-5562 · Offline".</summary>
    public static string Describe(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        var name = string.IsNullOrWhiteSpace(device.Model) ? device.Serial : device.Model;
        var state = device.State switch
        {
            DeviceState.Device => "Connected",
            DeviceState.Unauthorized => "Authorize USB debugging",
            DeviceState.Offline => "Offline",
            DeviceState.NoPermissions => "No permissions",
            _ => "Unknown state",
        };

        return string.Equals(name, device.Serial, StringComparison.Ordinal)
            ? $"{name} · {state}"
            : $"{name} · {device.Serial} · {state}";
    }

    /// <summary>The Device panel's status line for a single device.</summary>
    public static (string StatusText, bool IsConnected) StatusFor(DeviceInfo device)
    {
        ArgumentNullException.ThrowIfNull(device);

        return device.State switch
        {
            DeviceState.Unauthorized => ("Authorize USB debugging on the phone", false),
            DeviceState.Offline => ("Device offline", false),
            DeviceState.NoPermissions => ("adb has no permission to talk to the device", false),
            DeviceState.Device => ($"{device.Model ?? device.Serial} · Android {device.AndroidVersion ?? "?"} · Connected", true),
            _ => ("No device connected", false),
        };
    }
}
