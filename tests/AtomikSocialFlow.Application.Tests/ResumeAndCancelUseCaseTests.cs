using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Application.Tests;

public sealed class ResumeWorkflowUseCaseTests
{
    private sealed class SingleAutomationRegistry(IMobilePlatformAutomation automation) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            platform == automation.Platform
                ? Result<IMobilePlatformAutomation>.Success(automation)
                : Result<IMobilePlatformAutomation>.Failure(new Error("Platform.NotRegistered", "not registered"));

        public IReadOnlyList<PlatformCapabilities> All() => [automation.Capabilities];
    }

    private static WorkflowSnapshot MakeSnapshot(PlatformCapabilities capabilities, WorkflowState state, WorkflowStatus status, ManualActionRequest? pending)
    {
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("T", "D", capabilities).Value;
        var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, capabilities).Value;
        return new WorkflowSnapshot(Guid.NewGuid(), state, status, draft, FakeDevice.DefaultSerial, null, pending, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task ExecuteAsync_ScreenMatchesExpectedState_ReturnsResumeOutcome()
    {
        var automation = new FakePlatformAutomation();
        var pending = new ManualActionRequest(
            ManualActionKind.SelectMusic, "Select music", "instructions", null, WorkflowState.MusicSelection);
        var snapshot = MakeSnapshot(automation.Capabilities, WorkflowState.VideoSelectedInPlatform, WorkflowStatus.Paused, pending);
        var stateStore = new FakeWorkflowStateStore();
        stateStore.Seed(snapshot);
        var deviceService = new FakeDeviceService();
        deviceService.PublishDevices(FakeDevice.Pixel());
        automation.DetectedScreen = new PlatformScreen("SoundPicker", 0.95, WorkflowState.MusicSelection);
        var useCase = new ResumeWorkflowUseCase(stateStore, new SingleAutomationRegistry(automation), deviceService);

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        result.Value.DetectedScreen.Name.ShouldBe("SoundPicker");
    }

    [Fact]
    public async Task ExecuteAsync_ScreenDoesNotMatchExpectedState_ReturnsCannotResume()
    {
        var automation = new FakePlatformAutomation();
        var pending = new ManualActionRequest(
            ManualActionKind.SelectMusic, "Select music", "instructions", null, WorkflowState.MusicSelection);
        var snapshot = MakeSnapshot(automation.Capabilities, WorkflowState.VideoSelectedInPlatform, WorkflowStatus.Paused, pending);
        var stateStore = new FakeWorkflowStateStore();
        stateStore.Seed(snapshot);
        var deviceService = new FakeDeviceService();
        deviceService.PublishDevices(FakeDevice.Pixel());
        automation.DetectedScreen = new PlatformScreen("Home", 0.95, WorkflowState.PlatformAppOpened);
        var useCase = new ResumeWorkflowUseCase(stateStore, new SingleAutomationRegistry(automation), deviceService);

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Workflow.CannotResume");
    }

    [Fact]
    public async Task ExecuteAsync_NoSnapshot_ReturnsError()
    {
        var automation = new FakePlatformAutomation();
        var useCase = new ResumeWorkflowUseCase(new FakeWorkflowStateStore(), new SingleAutomationRegistry(automation), new FakeDeviceService());

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Workflow.NoSnapshot");
    }

    // Gap tests (A6): three branches of ResumeWorkflowUseCase.ExecuteAsync had no coverage —
    // a completed/cancelled/failed snapshot, an unregistered platform, and a lost device.
    [Fact]
    public async Task ExecuteAsync_SnapshotNotPaused_ReturnsCannotResumeWithoutTouchingTheDevice()
    {
        var automation = new FakePlatformAutomation();
        var snapshot = MakeSnapshot(automation.Capabilities, WorkflowState.ReadyForReview, WorkflowStatus.Completed, null);
        var stateStore = new FakeWorkflowStateStore();
        stateStore.Seed(snapshot);
        var deviceService = new FakeDeviceService();
        deviceService.PublishDevices(FakeDevice.Pixel());
        var useCase = new ResumeWorkflowUseCase(stateStore, new SingleAutomationRegistry(automation), deviceService);

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Workflow.CannotResume");
        automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task ExecuteAsync_PlatformNotRegistered_PropagatesRegistryError()
    {
        var automation = new FakePlatformAutomation();
        var pending = new ManualActionRequest(
            ManualActionKind.SelectMusic, "Select music", "instructions", null, WorkflowState.MusicSelection);
        var snapshot = MakeSnapshot(automation.Capabilities, WorkflowState.VideoSelectedInPlatform, WorkflowStatus.Paused, pending);
        var stateStore = new FakeWorkflowStateStore();
        stateStore.Seed(snapshot);
        var deviceService = new FakeDeviceService();
        deviceService.PublishDevices(FakeDevice.Pixel());
        var registry = new EmptyAutomationRegistry();
        var useCase = new ResumeWorkflowUseCase(stateStore, registry, deviceService);

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Platform.NotRegistered");
    }

    [Fact]
    public async Task ExecuteAsync_DeviceLost_MapsToDeviceLostError()
    {
        var automation = new FakePlatformAutomation();
        var pending = new ManualActionRequest(
            ManualActionKind.SelectMusic, "Select music", "instructions", null, WorkflowState.MusicSelection);
        var snapshot = MakeSnapshot(automation.Capabilities, WorkflowState.VideoSelectedInPlatform, WorkflowStatus.Paused, pending);
        var stateStore = new FakeWorkflowStateStore();
        stateStore.Seed(snapshot);
        var useCase = new ResumeWorkflowUseCase(stateStore, new SingleAutomationRegistry(automation), new DeviceLostDeviceService());

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Device.Lost");
    }

    [Fact]
    public async Task ExecuteAsync_DeviceNotFoundForOtherReason_PassesErrorThroughUnmapped()
    {
        var automation = new FakePlatformAutomation();
        var pending = new ManualActionRequest(
            ManualActionKind.SelectMusic, "Select music", "instructions", null, WorkflowState.MusicSelection);
        var snapshot = MakeSnapshot(automation.Capabilities, WorkflowState.VideoSelectedInPlatform, WorkflowStatus.Paused, pending);
        var stateStore = new FakeWorkflowStateStore();
        stateStore.Seed(snapshot);
        var deviceService = new FakeDeviceService(); // no devices published: GetInfoAsync -> Device.NotFound
        var useCase = new ResumeWorkflowUseCase(stateStore, new SingleAutomationRegistry(automation), deviceService);

        var result = await useCase.ExecuteAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Device.NotFound");
    }

    private sealed class EmptyAutomationRegistry : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            Result<IMobilePlatformAutomation>.Failure(new Error("Platform.NotRegistered", "not registered"));

        public IReadOnlyList<PlatformCapabilities> All() => [];
    }

    /// <summary>An <see cref="IDeviceService" /> whose <see cref="GetInfoAsync" /> always fails with an
    /// adb-style "device lost" code, so <see cref="ResumeWorkflowUseCase" />'s DeviceLost-mapping branch
    /// (distinct from a plain "not found") can be exercised without a real ADB client.</summary>
    private sealed class DeviceLostDeviceService : IDeviceService
    {
        public DeviceInfo? CurrentDevice => null;

        // Not called by ResumeWorkflowUseCase (which only calls GetInfoAsync below).
        public IAsyncEnumerable<IReadOnlyList<DeviceInfo>> ObserveDevices(CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<Result<DeviceInfo>> GetInfoAsync(string serial, CancellationToken cancellationToken) =>
            Task.FromResult(Result<DeviceInfo>.Failure(new Error("Adb.DeviceLost", "device disconnected")));

        public Task<Result<bool>> IsLockedAsync(string serial, CancellationToken cancellationToken) =>
            Task.FromResult(Result<bool>.Failure(new Error("Adb.DeviceLost", "device disconnected")));

        public Result<DeviceInfo> SelectDevice(string serial) => new Error("Device.NotFound", "not found");
    }
}

public sealed class CancelWorkflowUseCaseTests
{
    private sealed class SingleAutomationRegistry(IMobilePlatformAutomation automation) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) => Result<IMobilePlatformAutomation>.Success(automation);

        public IReadOnlyList<PlatformCapabilities> All() => [automation.Capabilities];
    }

    [Fact]
    public async Task ExecuteAsync_DelegatesToWorkflowCancelAsync()
    {
        var deviceService = new FakeDeviceService();
        deviceService.PublishDevices(FakeDevice.Pixel());
        var automation = new FakePlatformAutomation();
        var workflow = new PrepareShortWorkflow(
            deviceService,
            new SingleAutomationRegistry(automation),
            new FakeWorkflowStateStore(),
            new FakeDiagnosticsCollector(),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<PrepareShortWorkflow>.Instance,
            new TransferVideoUseCase(new FakeVideoTransferService()));
        automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("T", "D", automation.Capabilities).Value;
        var music = MusicSelection.Create(new MusicTrack("id", "A", "T"), MusicSelectionMode.Automatic);
        var draft = ShortDraft.Create(Platform.YouTube, video, music, AudioMix.Default, metadata, automation.Capabilities).Value;
        await workflow.RunAsync(new PrepareShortRequest(FakeDevice.DefaultSerial, draft), null, CancellationToken.None);
        workflow.Status.ShouldBe(WorkflowStatus.Paused);

        var useCase = new CancelWorkflowUseCase();
        await useCase.ExecuteAsync(workflow);

        workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
    }
}
