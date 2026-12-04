using System.Runtime.CompilerServices;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>The <see cref="IDeviceService" /> adapter over <see cref="IAdbClient" />: maps
/// <see cref="AdbDevice" /> to <see cref="DeviceInfo" />, enriching authorized devices with
/// <c>getprop</c> data (cached per serial so repeated ticks of the same device list don't re-query),
/// and only emits a new list when it actually changed.</summary>
public sealed class AdbDeviceService(IAdbClient client) : IDeviceService
{
    private readonly IAdbClient _client = client;
    private readonly Dictionary<string, DeviceInfo> _infoCache = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <inheritdoc />
    public DeviceInfo? CurrentDevice { get; private set; }

    /// <inheritdoc />
    public async IAsyncEnumerable<IReadOnlyList<DeviceInfo>> ObserveDevices([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IReadOnlyList<DeviceInfo>? previous = null;
        await foreach (var devices in _client.TrackDevicesAsync(cancellationToken).ConfigureAwait(false))
        {
            var mapped = new List<DeviceInfo>(devices.Count);
            foreach (var device in devices)
            {
                mapped.Add(await ResolveAsync(device, cancellationToken).ConfigureAwait(false));
            }

            if (previous is not null && previous.SequenceEqual(mapped))
            {
                continue;
            }

            previous = mapped;
            yield return mapped;
        }
    }

    /// <inheritdoc />
    public async Task<Result<DeviceInfo>> GetInfoAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        var result = await _client.GetDeviceInfoAsync(serial, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_gate)
            {
                _infoCache[serial] = result.Value;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Result<bool>> IsLockedAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        var result = await _client.ExecuteShellAsync(serial, KeyguardState.Command, options: null, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess
            ? KeyguardState.IsShowing(result.Value.StdOut)
            : Result<bool>.Failure(result.Error);
    }

    /// <inheritdoc />
    public Result<DeviceInfo> SelectDevice(string serial)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        DeviceInfo? cached;
        lock (_gate)
        {
            _infoCache.TryGetValue(serial, out cached);
        }

        if (cached is null)
        {
            return new Error("Device.NotFound", $"No known device with serial '{serial}'. Wait for it to be observed first.");
        }

        CurrentDevice = cached;
        return cached;
    }

    private async Task<DeviceInfo> ResolveAsync(AdbDevice device, CancellationToken cancellationToken)
    {
        if (device.State != DeviceState.Device)
        {
            var unauthorized = new DeviceInfo(device.Serial, device.Model, null, null, null, device.State, device.TransportId);
            lock (_gate)
            {
                _infoCache[device.Serial] = unauthorized;
            }

            return unauthorized;
        }

        DeviceInfo? cached;
        lock (_gate)
        {
            _infoCache.TryGetValue(device.Serial, out cached);
        }

        if (cached is not null && cached.State == DeviceState.Device)
        {
            return cached;
        }

        var enriched = await _client.GetDeviceInfoAsync(device.Serial, cancellationToken).ConfigureAwait(false);
        var info = enriched.IsSuccess
            ? enriched.Value
            : new DeviceInfo(device.Serial, device.Model, null, null, null, device.State, device.TransportId);

        lock (_gate)
        {
            _infoCache[device.Serial] = info;
        }

        return info;
    }
}
