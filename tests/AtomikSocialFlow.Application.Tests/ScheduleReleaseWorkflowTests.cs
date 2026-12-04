using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Application.Tests;

/// <summary>FR-20 (docs/plan/12 §3.4): the engine's one authorised final tap. The central property is that the
/// port's <c>ScheduleReleaseAsync</c> is called at most once per run, whatever happens around it.</summary>
public sealed class ScheduleReleaseWorkflowTests
{
    private sealed class SingleRegistry(IMobilePlatformAutomation automation) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            Result<IMobilePlatformAutomation>.Success(automation);

        public IReadOnlyList<PlatformCapabilities> All() => [automation.Capabilities];
    }

    /// <summary>Wraps the fake device service and, once <see cref="LockAfterReleaseCall" /> is on and the port was called,
    /// reports the phone as locked: the "it locked during the final tap" case.</summary>
    private sealed class LockingDeviceService(FakeDeviceService inner, Func<bool> portWasCalled) : IDeviceService
    {
        public bool LockAfterReleaseCall { get; set; }

        public DeviceInfo? CurrentDevice => inner.CurrentDevice;

        public IAsyncEnumerable<IReadOnlyList<DeviceInfo>> ObserveDevices(CancellationToken cancellationToken) => inner.ObserveDevices(cancellationToken);

        public Task<Result<DeviceInfo>> GetInfoAsync(string serial, CancellationToken cancellationToken) => inner.GetInfoAsync(serial, cancellationToken);

        public Task<Result<bool>> IsLockedAsync(string serial, CancellationToken cancellationToken) =>
            LockAfterReleaseCall && portWasCalled() ? Task.FromResult(Result<bool>.Success(true)) : inner.IsLockedAsync(serial, cancellationToken);

        public Result<DeviceInfo> SelectDevice(string serial) => inner.SelectDevice(serial);
    }

    private sealed class Harness
    {
        public FakeDeviceService DeviceService { get; } = new();

        public FakePlatformAutomation Automation { get; } = new();

        public FakeClock Clock { get; } = new();

        public LockingDeviceService Locking { get; }

        public PrepareShortWorkflow Workflow { get; }

        public Harness(bool supportsScheduledRelease = true)
        {
            DeviceService.PublishDevices(FakeDevice.Pixel());
            Automation.Capabilities = Automation.Capabilities with { SupportsDrafts = true, SupportsScheduledRelease = supportsScheduledRelease };
            Locking = new LockingDeviceService(DeviceService, () => Automation.CallLog.Contains("ScheduleReleaseAsync"));
            Workflow = new PrepareShortWorkflow(
                Locking,
                new SingleRegistry(Automation),
                new FakeWorkflowStateStore(),
                new FakeDiagnosticsCollector(),
                NullLogger<PrepareShortWorkflow>.Instance,
                new TransferVideoUseCase(new FakeVideoTransferService()),
                Clock);
        }

        public int ReleaseCalls => Automation.CallLog.Count(c => c == "ScheduleReleaseAsync");

        public ReleaseSchedule Schedule() => ReleaseSchedule.Create(Clock.UtcNow.AddDays(1), Clock.UtcNow).Value;

        public PrepareShortRequest Request(RunFinish finish)
        {
            var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
            var metadata = PublishMetadata.Create("Title", "Description", Automation.Capabilities).Value;
            var release = finish == RunFinish.ScheduleRelease ? Schedule() : null;
            var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, Automation.Capabilities, finish, release);
            draft.IsSuccess.ShouldBeTrue(draft.IsFailure ? draft.Error.Message : string.Empty);
            return new PrepareShortRequest(FakeDevice.DefaultSerial, draft.Value);
        }
    }

    [Fact]
    public async Task RunAsync_ScheduleRelease_Scheduled_CallsThePortOnceAfterReviewAndEndsInReleaseScheduled()
    {
        var harness = new Harness();
        var request = harness.Request(RunFinish.ScheduleRelease);

        var result = await harness.Workflow.RunAsync(request, null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.State.ShouldBe(WorkflowState.ReleaseScheduled);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.ReleaseCalls.ShouldBe(1);
        harness.Automation.ScheduledReleases.ShouldBe([request.Draft.Release!]);
        harness.Automation.CallLog.IndexOf("NavigateToReviewAsync").ShouldBeLessThan(harness.Automation.CallLog.IndexOf("ScheduleReleaseAsync"));
    }

    [Fact]
    public async Task RunAsync_ScheduleRelease_ConsistentWithCapabilityGate_PlatformWithoutSupportRejectsTheDraftBeforeAnyDeviceAction()
    {
        var harness = new Harness(supportsScheduledRelease: false);
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("Title", "Description", harness.Automation.Capabilities).Value;

        var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, harness.Automation.Capabilities, RunFinish.ScheduleRelease, harness.Schedule());

        draft.IsFailure.ShouldBeTrue();
        draft.Error.Code.ShouldBe("ShortDraft.ScheduledReleaseNotSupported");
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(RunFinish.StopAtReview, WorkflowState.ReadyForReview)]
    [InlineData(RunFinish.SaveDraft, WorkflowState.DraftSaved)]
    public async Task RunAsync_OtherFinishes_NeverCallScheduleReleaseEvenOnACapablePlatform(RunFinish finish, WorkflowState expected)
    {
        var harness = new Harness();

        await harness.Workflow.RunAsync(harness.Request(finish), null, CancellationToken.None);

        harness.Workflow.State.ShouldBe(expected);
        harness.Automation.CallLog.ShouldNotContain("ScheduleReleaseAsync");
        harness.Automation.ScheduledReleases.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_ScheduleTooSoonByRunTime_NeverCallsThePortAndPausesNamingTheFinalControlAsNotTapped()
    {
        var harness = new Harness();
        var request = harness.Request(RunFinish.ScheduleRelease);
        harness.Clock.Advance(TimeSpan.FromDays(1)); // the user sat on the review long enough that the schedule is now too close

        await harness.Workflow.RunAsync(request, null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);
        harness.Workflow.PendingAction.Instructions.ShouldContain("NOT tapped");
        harness.ReleaseCalls.ShouldBe(0);

        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.ReleaseCalls.ShouldBe(0);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.Warnings.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task RunAsync_ScheduleExactlyAtTheLeadTimeBoundary_StillCallsThePort()
    {
        var harness = new Harness();
        var request = harness.Request(RunFinish.ScheduleRelease);
        harness.Clock.Advance(request.Draft.Release!.PublishAt - harness.Clock.UtcNow - ReleaseSchedule.MinimumLeadTime);

        await harness.Workflow.RunAsync(request, null, CancellationToken.None);

        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_Held_PausesSayingNotTappedAndContinueNeverCallsThePortAgain()
    {
        var harness = new Harness();
        harness.Automation.ReleaseOutcome = new ReleaseOutcome.Held("read-back showed Dec 11");

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);
        harness.Workflow.PendingAction.Instructions.ShouldContain("NOT tapped");
        harness.Workflow.PendingAction.Instructions.ShouldContain("read-back showed Dec 11");

        var resumed = await harness.Workflow.ResumeAsync(CancellationToken.None);

        resumed.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.Warnings.ShouldNotBeEmpty();
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_TappedUnconfirmed_PausesSayingTappedAndContinueNeverCallsThePortAgain()
    {
        var harness = new Harness();
        harness.Automation.ReleaseOutcome = new ReleaseOutcome.TappedUnconfirmed("still on the details screen");

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);
        harness.Workflow.PendingAction.Instructions.ShouldContain("WAS tapped");
        harness.Workflow.PendingAction.Instructions.ShouldNotContain("NOT tapped");

        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PortFailure_PausesAsPossiblyTappedAndContinueNeverCallsThePortAgain()
    {
        var harness = new Harness();
        harness.Automation.ScheduleReleaseFailure = new Error("Adb.Timeout", "adb timed out");

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);
        harness.Workflow.PendingAction.Instructions.ShouldContain("may have been tapped");
        harness.Workflow.PendingAction.Instructions.ShouldContain("adb timed out");

        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PortThrows_PausesAsPossiblyTappedAndContinueNeverCallsThePortAgain()
    {
        var harness = new Harness();
        harness.Automation.ScheduleReleaseException = new InvalidOperationException("boom");

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);
        harness.Workflow.PendingAction.Instructions.ShouldContain("may have been tapped");

        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PortFailsWithDeviceLockedCode_IsNotTurnedIntoAnUnlockRetryOfTheStep()
    {
        // AttemptAsync converts a locked-phone failure into "unlock, then retry the same step" — for this step that
        // retry would be a second final tap, so a failure after the call is never reported as a step failure.
        var harness = new Harness();
        harness.Automation.ScheduleReleaseFailure = new Error("Automation.DeviceLocked", "locked");

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);

        harness.DeviceService.IsLocked = true;
        await harness.Workflow.ResumeAsync(CancellationToken.None);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);

        harness.DeviceService.IsLocked = false;
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PhoneLockedAndPortFailsWithItsOwnCode_StillNeverCallsThePortTwice()
    {
        var harness = new Harness();
        harness.Automation.ScheduleReleaseFailure = new Error("Adb.Timeout", "adb timed out");
        harness.DeviceService.IsLocked = false;

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);
        harness.DeviceService.IsLocked = true; // the phone locks while the user reads the pause
        await harness.Workflow.ResumeAsync(CancellationToken.None);
        harness.DeviceService.IsLocked = false;
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PhoneLockedBeforeTheStep_UnlockThenResumeCallsThePortExactlyOnce()
    {
        var harness = new Harness();
        var calls = 0;
        harness.Workflow.Progress += (_, e) =>
        {
            // lock the phone as the review step finishes, so the lock is found right before the release step
            if (e.State == WorkflowState.ReadyForReview && calls++ == 0)
            {
                harness.DeviceService.IsLocked = true;
            }
        };

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.ReleaseCalls.ShouldBe(0);

        harness.DeviceService.IsLocked = false;
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.State.ShouldBe(WorkflowState.ReleaseScheduled);
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_CancelledInTheMiddleOfThePortCall_EndsCancelledAndCannotBeResumedIntoASecondTap()
    {
        var harness = new Harness();
        harness.Automation.ScheduleReleaseException = new OperationCanceledException();

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
        var resumed = await harness.Workflow.ResumeAsync(CancellationToken.None);
        resumed.IsFailure.ShouldBeTrue();
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PortReportsUnsupported_FailsTheRunWithoutAPause()
    {
        var harness = new Harness();
        harness.Automation.ReleaseOutcome = new ReleaseOutcome.Unsupported();

        var result = await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.ReleaseCalls.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_StepFailsAfterThePortCallOnALockedPhone_UnlockRetryReRunsTheStepButNeverCallsThePortAgain()
    {
        // The engine turns a step failure on a locked phone into "unlock, then retry this same step". Unsupported is the one
        // outcome that is still a failure after the call, so this is the real route that re-runs ScheduleReleaseStep.
        var harness = new Harness();
        harness.Automation.ReleaseOutcome = new ReleaseOutcome.Unsupported();
        harness.Locking.LockAfterReleaseCall = true;

        await harness.Workflow.RunAsync(harness.Request(RunFinish.ScheduleRelease), null, CancellationToken.None);

        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.ReleaseCalls.ShouldBe(1);

        harness.Locking.LockAfterReleaseCall = false;
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.ReleaseCalls.ShouldBe(1);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);
        harness.Workflow.PendingAction.Instructions.ShouldContain("may have been tapped");
    }
}
