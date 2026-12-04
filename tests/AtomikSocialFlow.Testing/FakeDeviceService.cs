using System.Threading.Channels;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An in-memory <see cref="IDeviceService" />. Tests push device-list updates via
/// <see cref="PublishDevices" />; <see cref="ObserveDevices" /> streams them to any consumer.</summary>
public sealed class FakeDeviceService : IDeviceService
{
    private readonly Channel<IReadOnlyList<DeviceInfo>> _channel =
        Channel.CreateUnbounded<IReadOnlyList<DeviceInfo>>(new UnboundedChannelOptions { SingleReader = false });

    private readonly Dictionary<string, DeviceInfo> _known = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public DeviceInfo? CurrentDevice { get; private set; }

    /// <summary>Registers <paramref name="devices" /> as known (so <see cref="GetInfoAsync" />/<see cref="SelectDevice" />
    /// can find them) and publishes an updated device list to any observer.</summary>
    public void PublishDevices(params IReadOnlyList<DeviceInfo> devices)
    {
        foreach (var device in devices)
        {
            _known[device.Serial] = device;
        }

        _channel.Writer.TryWrite(devices);
    }

    /// <summary>Ends the device stream, so an active <see cref="ObserveDevices" /> enumeration completes.</summary>
    public void Complete() => _channel.Writer.TryComplete();

    /// <inheritdoc />
    public IAsyncEnumerable<IReadOnlyList<DeviceInfo>> ObserveDevices(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);

    /// <inheritdoc />
    public Task<Result<DeviceInfo>> GetInfoAsync(string serial, CancellationToken cancellationToken) =>
        Task.FromResult(_known.TryGetValue(serial, out var device)
            ? Result<DeviceInfo>.Success(device)
            : Result<DeviceInfo>.Failure(new Error("Device.NotFound", $"No device with serial '{serial}'.")));

    /// <summary>What <see cref="IsLockedAsync" /> reports; flip it to simulate the phone locking or the user unlocking it.</summary>
    public bool IsLocked { get; set; }

    /// <summary>When set, <see cref="IsLockedAsync" /> fails with this error (the lock state could not be read).</summary>
    public Error? LockCheckFailure { get; set; }

    /// <summary>How many times <see cref="IsLockedAsync" /> was called.</summary>
    public int LockChecks { get; private set; }

    /// <inheritdoc />
    public Task<Result<bool>> IsLockedAsync(string serial, CancellationToken cancellationToken)
    {
        LockChecks++;
        return Task.FromResult(LockCheckFailure is { } error ? Result<bool>.Failure(error) : Result<bool>.Success(IsLocked));
    }

    /// <inheritdoc />
    public Result<DeviceInfo> SelectDevice(string serial)
    {
        if (!_known.TryGetValue(serial, out var device))
        {
            return new Error("Device.NotFound", $"No device with serial '{serial}'.");
        }

        CurrentDevice = device;
        return device;
    }
}
