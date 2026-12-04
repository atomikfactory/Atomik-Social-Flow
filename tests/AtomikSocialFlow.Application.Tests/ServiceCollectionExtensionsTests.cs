using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Application.Tests;

public sealed class ServiceCollectionExtensionsTests
{
    private sealed class NoopAutomationRegistry : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            new Error("Platform.NotRegistered", "not registered");

        public IReadOnlyList<PlatformCapabilities> All() => [];
    }

    private static ServiceCollection BuildServices()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILogger<PrepareShortWorkflow>>(NullLogger<PrepareShortWorkflow>.Instance);
        services.AddSingleton<IDeviceService>(new FakeDeviceService());
        services.AddSingleton<IPlatformAutomationRegistry, NoopAutomationRegistry>();
        services.AddSingleton<IWorkflowStateStore>(new FakeWorkflowStateStore());
        services.AddSingleton<IDiagnosticsCollector>(new FakeDiagnosticsCollector());
        services.AddSingleton<IVideoTransferService>(new FakeVideoTransferService());
        services.AddSingleton<IMusicCatalog>(new FakeMusicCatalog());
        services.AddSingleton<ISettingsStore>(new FakeSettingsStore());
        services.AddSingleton<IFileSystem>(new FakeFileSystem());
        services.AddSingleton<IVideoProbe>(new FakeVideoProbe());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddApplicationCore();
        return services;
    }

    [Fact]
    public void AddApplicationCore_Registered_ResolvesPrepareShortWorkflow()
    {
        using var provider = BuildServices().BuildServiceProvider();

        provider.GetRequiredService<PrepareShortWorkflow>().ShouldNotBeNull();
        provider.GetRequiredService<PrepareBatchWorkflow>().ShouldNotBeNull();
        provider.GetRequiredService<ConnectDeviceUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<SelectVideoUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<TransferVideoUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<SelectMusicUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<ConfigureAudioUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<SetMetadataUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<CancelWorkflowUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<ResumeWorkflowUseCase>().ShouldNotBeNull();
        provider.GetRequiredService<RetryPolicy>().ShouldNotBeNull();
    }

    [Fact]
    public void AddApplicationCore_Registered_ResolvesPrepareShortWorkflowAsASingleton()
    {
        // The UI's WorkflowViewModel and PrepareBatchWorkflow must observe the very same run.
        using var provider = BuildServices().BuildServiceProvider();

        var first = provider.GetRequiredService<PrepareShortWorkflow>();
        var second = provider.GetRequiredService<PrepareShortWorkflow>();

        first.ShouldBeSameAs(second);
    }

    [Fact]
    public void AddApplicationCore_Registered_ResolvesPrepareBatchWorkflowAsASingleton()
    {
        // docs/plan/09 §5.1: the batch engine is registered as a singleton next to PrepareShortWorkflow
        // so the same instance (and the single inner PrepareShortWorkflow it drives) is reused across
        // the calls a UI makes over a batch's lifetime (RunAsync, then later ContinueAsync/ResumeAsync/...).
        using var provider = BuildServices().BuildServiceProvider();

        var first = provider.GetRequiredService<PrepareBatchWorkflow>();
        var second = provider.GetRequiredService<PrepareBatchWorkflow>();

        ReferenceEquals(first, second).ShouldBeTrue();
    }
}
