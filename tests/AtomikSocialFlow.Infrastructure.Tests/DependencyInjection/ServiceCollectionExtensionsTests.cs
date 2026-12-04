using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.DependencyInjection;
using AtomikSocialFlow.Infrastructure.Diagnostics;
using AtomikSocialFlow.Infrastructure.Logging;
using AtomikSocialFlow.Infrastructure.Tests.TestSupport;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog.Events;

namespace AtomikSocialFlow.Infrastructure.Tests.DependencyInjection;

public sealed class ServiceCollectionExtensionsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void AddInfrastructure_ResolvesEveryOwnedService()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IAdbClient>(new StubAdbClient());
        services.AddInfrastructure(new AppDataPaths(_root));

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<AppDataPaths>().ShouldNotBeNull();
        provider.GetRequiredService<IClock>().ShouldNotBeNull();
        provider.GetRequiredService<IFileSystem>().ShouldNotBeNull();
        provider.GetRequiredService<IMusicCatalog>().ShouldNotBeNull();
        provider.GetRequiredService<ISettingsStore>().ShouldNotBeNull();
        provider.GetRequiredService<IWorkflowStateStore>().ShouldNotBeNull();
        provider.GetRequiredService<IVideoProbe>().ShouldNotBeNull();
        provider.GetRequiredService<IDiagnosticsCollector>().ShouldNotBeNull();
        provider.GetRequiredService<FixtureRecorder>().ShouldNotBeNull();
    }

    [Fact]
    public void AddInfrastructure_SameCollectionResolvedTwice_ReturnsSingletons()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IAdbClient>(new StubAdbClient());
        services.AddInfrastructure(new AppDataPaths(_root));

        using var provider = services.BuildServiceProvider();

        provider.GetRequiredService<IMusicCatalog>().ShouldBeSameAs(provider.GetRequiredService<IMusicCatalog>());
    }

    [Fact]
    public void AddInfrastructureLogging_ThenAddInfrastructure_ShareTheSameRingBufferSink()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IAdbClient>(new StubAdbClient());
        services.AddInfrastructureLogging(new AppDataPaths(_root), LogEventLevel.Information);
        services.AddInfrastructure(new AppDataPaths(_root));

        using var provider = services.BuildServiceProvider();
        var logger = provider.GetRequiredService<ILogger<ServiceCollectionExtensionsTests>>();
        logger.LogInformation("visible in shared ring buffer");

        var ringBuffer = provider.GetRequiredService<RingBufferLogSink>();
        ringBuffer.GetLines().ShouldContain(line => line.Contains("visible in shared ring buffer", StringComparison.Ordinal));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
