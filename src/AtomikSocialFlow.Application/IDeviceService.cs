using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Observes connected devices and tracks which one the current run is bound to.</summary>
public interface IDeviceService
{
    /// <summary>The device currently selected for a workflow run, or null when none is selected.</summary>
    DeviceInfo? CurrentDevice { get; }

    /// <summary>A live stream of the connected-device list; a new item is produced whenever it changes
    /// (plug/unplug, authorization change). Implementations should avoid busy polling (FR-01).</summary>
    IAsyncEnumerable<IReadOnlyList<DeviceInfo>> ObserveDevices(CancellationToken cancellationToken);

    /// <summary>Fetches current info for the device with <paramref name="serial" />.</summary>
    Task<Result<DeviceInfo>> GetInfoAsync(string serial, CancellationToken cancellationToken);

    /// <summary>True when the device with <paramref name="serial" /> shows its lock screen (locked or asleep), so
    /// nothing on it can be driven until the user unlocks it. A failure means the state could not be read.</summary>
    Task<Result<bool>> IsLockedAsync(string serial, CancellationToken cancellationToken);

    /// <summary>Binds subsequent workflow runs to the device with <paramref name="serial" />,
    /// updating <see cref="CurrentDevice" />.</summary>
    Result<DeviceInfo> SelectDevice(string serial);
}
