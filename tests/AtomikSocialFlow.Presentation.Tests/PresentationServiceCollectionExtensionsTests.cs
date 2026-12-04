using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class PresentationServiceCollectionExtensionsTests
{
    private sealed class SingleAutomationRegistry(IMobilePlatformAutomation automation) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            platform == automation.Platform
                ? Result<IMobilePlatformAutomation>.Success(automation)
                : Result<IMobilePlatformAutomation>.Failure(new Error("Platform.NotRegistered", "not registered"));

        public IReadOnlyList<PlatformCapabilities> All() => [automation.Capabilities];
    }

    private sealed class NoOpFilePicker : IFilePicker
    {
        public Task<string?> PickVideoFileAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    private sealed class NoOpShellLauncher : IShellLauncher
    {
        public void OpenFolder(string path)
        {
        }
    }

    private sealed class NoOpFixtureRecorder : IFixtureRecorder
    {
        public Task<Result<string>> RecordAsync(string serial, string screenName, CancellationToken cancellationToken) =>
            Task.FromResult(Result<string>.Success(string.Empty));
    }

    [Fact]
    public void AddPresentation_SharesOneInstanceOfEachChildViewModel_SoThePrepareGuardSeesTheUsersInput()
    {
        // With transient registrations, WorkflowViewModel listened to private copies of the child view
        // models while the page bound to MainViewModel's copies: typing a title never reached the guard
        // and Prepare stayed disabled (first end-user install, 2026-09-22).
        using var provider = BuildProvider();
        var main = provider.GetRequiredService<MainViewModel>();

        (main.Workflow.PrepareBlockers ?? string.Empty).ShouldContain("enter a title");
        main.Metadata.Title = "A title typed in the UI";

        (main.Workflow.PrepareBlockers ?? string.Empty).ShouldNotContain("enter a title");
        provider.GetRequiredService<MainViewModel>().ShouldBeSameAs(main);
        provider.GetRequiredService<DeviceViewModel>().ShouldBeSameAs(main.Device);
        provider.GetRequiredService<MetadataViewModel>().ShouldBeSameAs(main.Metadata);
    }

    private static ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddApplicationCore();
        services.AddSingleton<IDeviceService>(new FakeDeviceService());
        services.AddSingleton<IMusicCatalog>(new FakeMusicCatalog());
        services.AddSingleton<ISettingsStore>(new FakeSettingsStore());
        services.AddSingleton<IVideoProbe>(new FakeVideoProbe());
        services.AddSingleton<IFileSystem>(new FakeFileSystem());
        services.AddSingleton<IWorkflowStateStore>(new FakeWorkflowStateStore());
        services.AddSingleton<IDiagnosticsCollector>(new FakeDiagnosticsCollector());
        services.AddSingleton<IVideoTransferService>(new FakeVideoTransferService());
        services.AddSingleton<IPlatformAutomationRegistry>(new SingleAutomationRegistry(new FakePlatformAutomation()));
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<IFilePicker, NoOpFilePicker>();
        services.AddSingleton<IShellLauncher, NoOpShellLauncher>();
        services.AddSingleton<IFixtureRecorder, NoOpFixtureRecorder>();
        services.AddPresentation();
        return services.BuildServiceProvider();
    }

    [Fact]
    public void AddPresentation_Resolves_MainViewModel()
    {
        var services = new ServiceCollection();
        services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddApplicationCore();
        services.AddSingleton<IDeviceService>(new FakeDeviceService());
        services.AddSingleton<IMusicCatalog>(new FakeMusicCatalog());
        services.AddSingleton<ISettingsStore>(new FakeSettingsStore());
        services.AddSingleton<IVideoProbe>(new FakeVideoProbe());
        services.AddSingleton<IFileSystem>(new FakeFileSystem());
        services.AddSingleton<IWorkflowStateStore>(new FakeWorkflowStateStore());
        services.AddSingleton<IDiagnosticsCollector>(new FakeDiagnosticsCollector());
        services.AddSingleton<IVideoTransferService>(new FakeVideoTransferService());
        services.AddSingleton<IPlatformAutomationRegistry>(new SingleAutomationRegistry(new FakePlatformAutomation()));
        services.AddSingleton<IAdbClient>(new FakeAdbClient());
        services.AddSingleton<IClock>(new FakeClock());
        services.AddSingleton<IFilePicker, NoOpFilePicker>();
        services.AddSingleton<IShellLauncher, NoOpShellLauncher>();
        services.AddSingleton<IFixtureRecorder, NoOpFixtureRecorder>();
        services.AddPresentation();

        using var provider = services.BuildServiceProvider();
        var mainViewModel = provider.GetRequiredService<MainViewModel>();

        mainViewModel.ShouldNotBeNull();
        mainViewModel.Device.ShouldNotBeNull();
        mainViewModel.Video.ShouldNotBeNull();
        mainViewModel.Workflow.ShouldNotBeNull();
    }
}
