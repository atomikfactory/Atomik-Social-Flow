using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(Action<AdbOptionsConfig>? configure = null)
    {
        var services = new ServiceCollection();
        AddNullLogging(services);
        services.AddAdbInfrastructure(configure);
        return services.BuildServiceProvider();
    }

    // The full Microsoft.Extensions.Logging package (which provides the familiar AddLogging()
    // extension) is not in Directory.Packages.props; only .Abstractions is, so composition roots in
    // this suite wire up no-op loggers directly instead.
    private static void AddNullLogging(IServiceCollection services)
    {
        services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
    }

    [Fact]
    public void AddAdbInfrastructure_RegistersIAdbLocatorAsSingleton()
    {
        using var provider = BuildProvider();

        var first = provider.GetRequiredService<IAdbLocator>();
        var second = provider.GetRequiredService<IAdbLocator>();

        first.ShouldBeSameAs(second);
    }

    [Fact]
    public void AddAdbInfrastructure_RegistersIAdbClientAsSingleton()
    {
        using var provider = BuildProvider();

        var first = provider.GetRequiredService<IAdbClient>();
        var second = provider.GetRequiredService<IAdbClient>();

        first.ShouldBeOfType<AdbClient>();
        first.ShouldBeSameAs(second);
    }

    [Fact]
    public void AddAdbInfrastructure_RegistersDeviceServiceAndVideoTransferService()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IDeviceService>().ShouldBeOfType<AdbDeviceService>();
        provider.GetRequiredService<IVideoTransferService>().ShouldBeOfType<AdbVideoTransferService>();
    }

    [Fact]
    public void AddAdbInfrastructure_NoClockAlreadyRegistered_RegistersSystemClock()
    {
        using var provider = BuildProvider();

        provider.GetRequiredService<IClock>().ShouldBeOfType<SystemClock>();
    }

    [Fact]
    public void AddAdbInfrastructure_ClockAlreadyRegistered_DoesNotOverrideIt()
    {
        var services = new ServiceCollection();
        AddNullLogging(services);
        var existing = new StubClock();
        services.AddSingleton<IClock>(existing);
        services.AddAdbInfrastructure();
        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IClock>().ShouldBeSameAs(existing);
    }

    [Fact]
    public void AddAdbInfrastructure_ConfigureSetsAdbPathOverride_LocatorUsesIt()
    {
        using var provider = BuildProvider(config => config.AdbPathOverride = @"C:\custom\adb.exe");

        var locator = provider.GetRequiredService<IAdbLocator>();
        var result = locator.Locate();

        // The override does not exist on disk in a test environment, but the locator should still
        // report the AdbNotFound error mentioning that exact configured path rather than falling back.
        result.IsFailure.ShouldBeTrue();
        result.Error.Message.ShouldContain(@"C:\custom\adb.exe");
    }

    private sealed class StubClock : IClock
    {
        public DateTimeOffset UtcNow => DateTimeOffset.UnixEpoch;

        public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Fact]
    public void AddAdbInfrastructure_RegistersIScreenRotationLockAsSingleton()
    {
        using var provider = BuildProvider();

        var first = provider.GetRequiredService<IScreenRotationLock>();

        first.ShouldBeOfType<AdbScreenRotationLock>();
        first.ShouldBeSameAs(provider.GetRequiredService<IScreenRotationLock>());
    }
}
