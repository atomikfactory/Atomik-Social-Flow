using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Locating;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>DI registration for the ADB infrastructure: <see cref="IAdbLocator" />, <see cref="IAdbClient" />,
/// and the <see cref="IDeviceService" />/<see cref="IVideoTransferService" /> Application ports backed by it.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Registers the ADB-backed infrastructure as singletons. A <see cref="Application.IClock" />
    /// is registered only when the caller has not already registered one (<see cref="SystemClock" />).</summary>
    public static IServiceCollection AddAdbInfrastructure(this IServiceCollection services, Action<AdbOptionsConfig>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        var config = new AdbOptionsConfig();
        configure?.Invoke(config);

        services.TryAddSingleton<IClock, SystemClock>();
        services.AddSingleton<IAdbLocator>(_ => new AdbLocator(config.AdbPathOverride));
        services.AddSingleton<IAdbClient, AdbClient>();
        services.AddSingleton<IDeviceService, AdbDeviceService>();
        services.AddSingleton<IVideoTransferService, AdbVideoTransferService>();
        services.AddSingleton<IScreenRotationLock, AdbScreenRotationLock>();

        return services;
    }
}
