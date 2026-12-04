using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Fetches info for a device by serial, ahead of binding a workflow run to it.</summary>
public sealed class ConnectDeviceUseCase(IDeviceService deviceService)
{
    private readonly IDeviceService _deviceService = deviceService;

    /// <summary>Fetches info for the device with <paramref name="serial" />.</summary>
    public Task<Result<DeviceInfo>> ExecuteAsync(string serial, CancellationToken cancellationToken) =>
        _deviceService.GetInfoAsync(serial, cancellationToken);
}
