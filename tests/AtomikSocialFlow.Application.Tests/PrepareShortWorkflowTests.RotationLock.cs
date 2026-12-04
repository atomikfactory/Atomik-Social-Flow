using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Application.Tests;

/// <summary>The portrait lock is held for each active segment of a run and released on every way out of it.</summary>
public sealed partial class PrepareShortWorkflowTests
{
    [Fact]
    public async Task RotationLock_IsHeldWhileEveryStepRuns_AndReleasedWhenTheRunCompletes()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        var heldDuringCalls = new List<bool>();
        harness.Automation.OnCall = _ => heldDuringCalls.Add(rotation.IsHeld);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        heldDuringCalls.ShouldNotBeEmpty();
        heldDuringCalls.ShouldAllBe(held => held);
        rotation.Events.ShouldBe(["acquire", "release"]);
        rotation.LastSerial.ShouldBe(FakeDevice.DefaultSerial);
    }

    [Fact]
    public async Task RotationLock_IsReleasedWhenAStepFails()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.SelectVideoFailure = new Error("Fake.Boom", "boom");

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        rotation.Events.ShouldBe(["acquire", "release"]);
    }

    [Fact]
    public async Task RotationLock_IsReleasedWhenAStepThrows()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.SelectMusicException = new InvalidOperationException("boom");

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        rotation.Events.ShouldBe(["acquire", "release"]);
    }

    [Fact]
    public async Task RotationLock_IsReleasedWhenTheRunIsCancelledMidStep()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.OnCall = name =>
        {
            if (name == "SelectVideoAsync")
            {
                throw new OperationCanceledException();
            }
        };

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
        rotation.Events.ShouldBe(["acquire", "release"]);
    }

    [Fact]
    public async Task RotationLock_IsReleasedWhenTheRunPauses_AndNotHeldWhilePaused()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        rotation.IsHeld.ShouldBeFalse();
        rotation.Events.ShouldBe(["acquire", "release"]);
    }

    [Fact]
    public async Task RotationLock_IsAcquiredAgainOnResume_HeldWhileTheStepsRun_AndReleasedWhenDone()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        var heldDuringCalls = new List<bool>();
        harness.Automation.OnCall = _ => heldDuringCalls.Add(rotation.IsHeld);
        harness.Automation.MusicVerification = new MusicVerification.Verified("Atomik Circus - My Song");

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        heldDuringCalls.ShouldNotBeEmpty();
        heldDuringCalls.ShouldAllBe(held => held);
        rotation.Events.ShouldBe(["acquire", "release", "acquire", "release"]);
    }

    [Fact]
    public async Task RotationLock_IsReleasedWhenAResumeEndsPausedAgain()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Automation.MusicVerification = new MusicVerification.Mismatch("Other - Song");

        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        rotation.IsHeld.ShouldBeFalse();
        rotation.Events.ShouldBe(["acquire", "release", "acquire", "release"]);
    }

    [Fact]
    public async Task RunAsync_CancelledWhileTheLockIsBeingAcquired_RunsNoStepAndReleasesTheLock()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        rotation.OnAcquire = () => harness.Workflow.CancelAsync();

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
        harness.Automation.CallLog.ShouldBeEmpty();
        rotation.Events.ShouldBe(["acquire", "release"]);
    }

    [Fact]
    public async Task ResumeAsync_CancelledWhileTheLockIsBeingAcquired_RunsNoStepStaysCancelledAndDoesNotThrow()
    {
        var rotation = new FakeScreenRotationLock();
        var harness = new Harness(rotation);
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Automation.CallLog.Clear();
        rotation.OnAcquire = () => harness.Workflow.CancelAsync();

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
        harness.Automation.CallLog.ShouldBeEmpty();
        rotation.IsHeld.ShouldBeFalse();
        rotation.Events.ShouldBe(["acquire", "release", "acquire", "release"]);
    }

    [Fact]
    public async Task RunAsync_WithoutARotationLock_WorksAsBefore()
    {
        var harness = new Harness();

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
    }

    [Fact]
    public async Task RunAsync_WhenTheLockMisbehavesAndThrows_StillRunsTheSteps()
    {
        var rotation = new FakeScreenRotationLock { OnAcquire = () => throw new InvalidOperationException("broken lock") };
        var harness = new Harness(rotation);

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
    }
}
