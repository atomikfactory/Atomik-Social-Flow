using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Application.Tests;

public sealed class PrepareBatchWorkflowTests
{
    private static ShortDraft MakeDraft(FakePlatformAutomation automation, RunFinish finish, bool withMusic = true, ReleaseSchedule? release = null)
    {
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var description = automation.Capabilities.SupportsDescription ? "Description" : string.Empty;
        var metadata = PublishMetadata.Create("Title", description, automation.Capabilities).Value;
        MusicSelection? music = withMusic && automation.Capabilities.SupportsMusicSelection
            ? MusicSelection.Create(new MusicTrack("id-1", "Atomik Circus", "My Song"), MusicSelectionMode.Automatic)
            : null;
        var draft = ShortDraft.Create(automation.Platform, video, music, AudioMix.Default, metadata, automation.Capabilities, finish, release);
        draft.IsSuccess.ShouldBeTrue(draft.IsFailure ? draft.Error.Message : string.Empty);
        return draft.Value;
    }

    private sealed class Harness
    {
        public FakeDeviceService DeviceService { get; } = new();

        public MultiAutomationRegistry Registry { get; } = new();

        public FakeWorkflowStateStore StateStore { get; } = new();

        public FakeDiagnosticsCollector Diagnostics { get; } = new();

        public FakeVideoTransferService TransferService { get; } = new();

        public PrepareShortWorkflow Inner { get; }

        public PrepareBatchWorkflow Batch { get; }

        public Harness()
        {
            DeviceService.PublishDevices(FakeDevice.Pixel());
            Inner = new PrepareShortWorkflow(
                DeviceService,
                Registry,
                StateStore,
                Diagnostics,
                NullLogger<PrepareShortWorkflow>.Instance,
                new TransferVideoUseCase(TransferService));
            Batch = new PrepareBatchWorkflow(Inner);
        }

        public static PrepareBatchRequest MakeRequest(RunFinish finish, params IReadOnlyList<FakePlatformAutomation> automations)
        {
            var drafts = automations.Select(a => MakeDraft(a, finish)).ToList();
            return new PrepareBatchRequest(FakeDevice.DefaultSerial, drafts);
        }
    }

    [Fact]
    public void Constructor_NullInner_Throws()
    {
        Should.Throw<ArgumentNullException>(() => new PrepareBatchWorkflow(null!));
    }

    [Fact]
    public async Task RunAsync_ThreePlatformsStopAtReview_PausesAtEachThenAllReadyForReviewOnceContinued()
    {
        // AC-P4 (docs/plan/09 §5.1): every platform pauses for the user to publish by hand, in order.
        var harness = new Harness();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram, harness.Registry.TikTok);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.YouTube);
        harness.Batch.CurrentIndex.ShouldBe(0);
        harness.Batch.Count.ShouldBe(3);

        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.Instagram);
        harness.Batch.CurrentIndex.ShouldBe(1);

        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.TikTok);
        harness.Batch.CurrentIndex.ShouldBe(2);

        var result = await harness.Batch.ContinueAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Batch.Status.ShouldBe(BatchStatus.Completed);
        harness.Batch.Results.Select(r => r.Platform).ShouldBe([Platform.YouTube, Platform.Instagram, Platform.TikTok]);
        harness.Batch.Results.ShouldAllBe(r => r.Outcome is BatchPlatformOutcome.ReadyForReview);
    }

    [Fact]
    public async Task RunAsync_ThreePlatformsSaveDraft_NoPauseAllDraftSavedAndSaveDraftCalledOncePerPlatform()
    {
        // AC-I7/K7/AC-Y-draft-style coverage at the batch level (docs/plan/09 §5.2): Finish = SaveDraft
        // never pauses; the queue runs YouTube -> Instagram -> TikTok straight through.
        var harness = new Harness();
        harness.Registry.YouTube.Capabilities = harness.Registry.YouTube.Capabilities with { SupportsDrafts = true };
        var request = Harness.MakeRequest(RunFinish.SaveDraft, harness.Registry.YouTube, harness.Registry.Instagram, harness.Registry.TikTok);

        var result = await harness.Batch.RunAsync(request, null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Batch.Status.ShouldBe(BatchStatus.Completed);
        harness.Batch.Results.ShouldAllBe(r => r.Outcome is BatchPlatformOutcome.DraftSaved);
        harness.Registry.YouTube.CallLog.Count(c => c == "SaveDraftAsync").ShouldBe(1);
        harness.Registry.Instagram.CallLog.Count(c => c == "SaveDraftAsync").ShouldBe(1);
        harness.Registry.TikTok.CallLog.Count(c => c == "SaveDraftAsync").ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PhoneLockedOnFirstPlatform_PausesOnItAndRetriesItAfterUnlock_NeverJumpsToTheNext()
    {
        // Field report 2026-09-23: a locked phone failed YouTube and "Continue" moved the batch on to TikTok.
        var harness = new Harness();
        harness.DeviceService.IsLocked = true;
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.TikTok);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.Paused);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.YouTube);
        harness.Batch.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.Batch.LastError.ShouldBeNull();
        harness.Registry.TikTok.CallLog.ShouldBeEmpty();

        harness.DeviceService.IsLocked = false;
        await harness.Batch.ResumeAsync(CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.YouTube);
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
        harness.Registry.YouTube.CallLog.Count(c => c == "OpenAppAsync").ShouldBe(1);
        harness.Registry.TikTok.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_FailureOnSecondPlatform_FirstStaysReadyForReview_ContinueRunsThirdWithMixedSummary()
    {
        var harness = new Harness();
        harness.Registry.Instagram.OpenAppFailure = new Error("Instagram.CouldNotOpen", "boom");
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram, harness.Registry.TikTok);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);

        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserDecision);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.Instagram);
        harness.Batch.LastError.ShouldNotBeNull();
        harness.Batch.LastError!.Code.ShouldBe("Instagram.CouldNotOpen");

        // First platform is unaffected by the second's failure.
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();

        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.TikTok);

        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.Completed);

        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
        harness.Batch.Results[1].Outcome.ShouldBeOfType<BatchPlatformOutcome.Failed>();
        ((BatchPlatformOutcome.Failed)harness.Batch.Results[1].Outcome).Error.Code.ShouldBe("Instagram.CouldNotOpen");
        harness.Batch.Results[2].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
    }

    [Fact]
    public async Task RetryCurrentAsync_AfterFailure_RerunsTheSamePlatform()
    {
        var harness = new Harness();
        harness.Registry.Instagram.OpenAppFailure = new Error("Instagram.CouldNotOpen", "boom");
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserDecision);
        harness.Batch.CurrentIndex.ShouldBe(1);

        harness.Registry.Instagram.OpenAppFailure = null;
        var result = await harness.Batch.RetryCurrentAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Batch.CurrentIndex.ShouldBe(1);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.Instagram);
        harness.Batch.LastError.ShouldBeNull();
        harness.Batch.Results[1].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
    }

    [Fact]
    public async Task RetryCurrentAsync_WhenNotAwaitingADecision_IsRefused()
    {
        var harness = new Harness();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube);
        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);

        var result = await harness.Batch.RetryCurrentAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Batch.CannotRetry");
    }

    [Fact]
    public async Task SkipCurrentAsync_WhilePausedOnInnerManualAction_CancelsInnerRunRecordsSkippedAndMovesOn()
    {
        var harness = new Harness();
        harness.Registry.YouTube.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.Paused);
        harness.Batch.PendingAction.ShouldNotBeNull();
        harness.Batch.PendingAction!.Kind.ShouldBe(ManualActionKind.SelectMusic);

        var result = await harness.Batch.SkipCurrentAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        // The inner run was cancelled rather than left to finish: YouTube's automation never saw the
        // later steps (NavigateToReviewAsync) that a completed run would have called. (`Inner` is one
        // shared instance reused for every platform, so by now its own Status reflects Instagram's run,
        // not this cancellation, which is why the check is on the automation's call log instead.)
        harness.Registry.YouTube.CallLog.ShouldNotContain("NavigateToReviewAsync");
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.Skipped>();
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.Instagram);
    }

    [Fact]
    public async Task SkipCurrentAsync_WhileAwaitingUserDecision_IsRefused()
    {
        var harness = new Harness();
        harness.Registry.Instagram.OpenAppFailure = new Error("Instagram.CouldNotOpen", "boom");
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram);
        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        await harness.Batch.ContinueAsync(CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserDecision);

        var result = await harness.Batch.SkipCurrentAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Batch.CannotSkip");
    }

    [Fact]
    public async Task CancelAsync_WhileAwaitingUserPublish_KeepsResolvedOutcomeAndMarksRemainingNotStarted()
    {
        var harness = new Harness();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram, harness.Registry.TikTok);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);

        await harness.Batch.CancelAsync();

        harness.Batch.Status.ShouldBe(BatchStatus.Cancelled);
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
        harness.Batch.Results[1].Outcome.ShouldBeOfType<BatchPlatformOutcome.NotStarted>();
        harness.Batch.Results[2].Outcome.ShouldBeOfType<BatchPlatformOutcome.NotStarted>();
    }

    [Fact]
    public async Task CancelAsync_WhilePausedOnInnerManualAction_CancelsInnerRunAndMarksCurrentAndRemainingNotStarted()
    {
        var harness = new Harness();
        harness.Registry.YouTube.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.Paused);

        await harness.Batch.CancelAsync();

        harness.Inner.Status.ShouldBe(WorkflowStatus.Cancelled);
        harness.Batch.Status.ShouldBe(BatchStatus.Cancelled);
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.NotStarted>();
        harness.Batch.Results[1].Outcome.ShouldBeOfType<BatchPlatformOutcome.NotStarted>();
    }

    [Fact]
    public async Task ResumeAsync_AfterInnerManualAction_ReVerifiesThenContinuesThatPlatformToReadyForReview()
    {
        var harness = new Harness();
        harness.Registry.YouTube.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.Paused);
        harness.Batch.PendingAction.ShouldBe(harness.Inner.PendingAction);

        harness.Registry.YouTube.MusicVerification = new MusicVerification.Verified("Atomik Circus - My Song");
        var result = await harness.Batch.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.YouTube);
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
    }

    [Fact]
    public async Task ResumeAsync_WhenNotPaused_IsRefused()
    {
        var harness = new Harness();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube);
        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);

        var result = await harness.Batch.ResumeAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Batch.CannotResume");
    }

    [Fact]
    public async Task RunAsync_Progress_EmitsStartedThenOutcomePerPlatformInOrderThenCompleted()
    {
        var harness = new Harness();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.Instagram);
        var events = new List<BatchProgress>();
        harness.Batch.Progress += (_, e) => events.Add(e);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        await harness.Batch.ContinueAsync(CancellationToken.None);
        await harness.Batch.ContinueAsync(CancellationToken.None);

        events.Select(e => (e.Platform, e.Message)).ShouldBe([
            (Platform.YouTube, "Started"),
            (Platform.YouTube, "ReadyForReview"),
            (Platform.Instagram, "Started"),
            (Platform.Instagram, "ReadyForReview"),
            (Platform.Instagram, "Completed"),
        ]);
        events.ShouldAllBe(e => e.Count == 2);
        events[0].Index.ShouldBe(0);
        events[2].Index.ShouldBe(1);
        events[^1].Index.ShouldBe(2);
        events[^1].Status.ShouldBe(BatchStatus.Completed);
    }

    [Fact]
    public async Task RunAsync_SinglePlatformBatch_BehavesLikeAPlainRunThenNeedsOneContinueToComplete()
    {
        var harness = new Harness();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube);

        var result = await harness.Batch.RunAsync(request, null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Batch.Count.ShouldBe(1);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Inner.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Inner.Status.ShouldBe(WorkflowStatus.Completed);

        await harness.Batch.ContinueAsync(CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.Completed);
        harness.Batch.Results.Single().Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
    }

    [Fact]
    public async Task RunAsync_EmptyDrafts_IsRejected()
    {
        var harness = new Harness();
        var request = new PrepareBatchRequest(FakeDevice.DefaultSerial, []);

        var result = await harness.Batch.RunAsync(request, null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Batch.NoDrafts");
    }

    // ---- A failed music step no longer stops the run, even inside a batch (docs/plan/11, 2026-09-28) ----

    [Fact]
    public async Task RunAsync_TikTokMusicSelectionFails_SkipsMusicAndTheBatchContinuesWithWarningInItsOutcome()
    {
        var harness = new Harness();
        harness.Registry.TikTok.SelectMusicFailure = new Error(
            "Selector.NotFound", "Selector 'sound.searchButton' did not resolve against the current screen");
        harness.Registry.TikTok.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();
        var request = Harness.MakeRequest(RunFinish.StopAtReview, harness.Registry.YouTube, harness.Registry.TikTok);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.YouTube);

        var result = await harness.Batch.ContinueAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.TikTok);
        harness.Registry.TikTok.CallLog.ShouldContain("LeaveMusicPickerAsync");
        harness.Registry.TikTok.CallLog.ShouldNotContain("ConfigureAudioMixAsync");
        harness.Registry.TikTok.CallLog.ShouldContain("EnterMetadataAsync");
        harness.Batch.Results[1].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReadyForReview>();
        harness.Batch.Results[1].Warnings.ShouldHaveSingleItem();
        harness.Batch.Results[1].Warnings[0].ShouldContain("Music not added on TikTok");
        // Unaffected: the first (successful) platform carries no warning of its own.
        harness.Batch.Results[0].Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_MixedFinishes_YouTubeSchedulesAndAdvancesWithoutPausingWhileOthersStopAtReview()
    {
        // AC-12.6 (docs/plan/12): only the YouTube draft carries ScheduleRelease; the others keep the user's finish.
        var harness = new Harness();
        harness.Registry.YouTube.Capabilities = harness.Registry.YouTube.Capabilities with { SupportsScheduledRelease = true };
        var schedule = ReleaseSchedule.Create(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow).Value;
        var youTubeDraft = MakeDraft(harness.Registry.YouTube, RunFinish.ScheduleRelease, release: schedule);
        var tikTokDraft = MakeDraft(harness.Registry.TikTok, RunFinish.StopAtReview);
        var instagramDraft = MakeDraft(harness.Registry.Instagram, RunFinish.SaveDraft);
        var request = new PrepareBatchRequest(FakeDevice.DefaultSerial, [youTubeDraft, tikTokDraft, instagramDraft]);
        var progress = new List<string>();
        harness.Batch.Progress += (_, e) => progress.Add($"{e.Platform}:{e.Message}");

        await harness.Batch.RunAsync(request, null, CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.AwaitingUserPublish);
        harness.Batch.CurrentPlatform.ShouldBe(Platform.TikTok);
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReleaseScheduled>();
        progress.ShouldContain("YouTube:ReleaseScheduled");

        await harness.Batch.ContinueAsync(CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.Completed);
        harness.Batch.Results.Select(r => r.Outcome.GetType()).ShouldBe(
            [typeof(BatchPlatformOutcome.ReleaseScheduled), typeof(BatchPlatformOutcome.ReadyForReview), typeof(BatchPlatformOutcome.DraftSaved)]);
        harness.Registry.YouTube.CallLog.Count(c => c == "ScheduleReleaseAsync").ShouldBe(1);
        harness.Registry.TikTok.CallLog.ShouldNotContain("ScheduleReleaseAsync");
        harness.Registry.Instagram.CallLog.ShouldNotContain("ScheduleReleaseAsync");
    }

    [Fact]
    public async Task RunAsync_ScheduleHeld_PausesTheBatchAndResumeNeverCallsScheduleReleaseAgain()
    {
        var harness = new Harness();
        harness.Registry.YouTube.Capabilities = harness.Registry.YouTube.Capabilities with { SupportsScheduledRelease = true };
        harness.Registry.YouTube.ReleaseOutcome = new ReleaseOutcome.Held("mismatch");
        var schedule = ReleaseSchedule.Create(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow).Value;
        var request = new PrepareBatchRequest(FakeDevice.DefaultSerial, [MakeDraft(harness.Registry.YouTube, RunFinish.ScheduleRelease, release: schedule)]);

        await harness.Batch.RunAsync(request, null, CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.Paused);
        harness.Batch.PendingAction!.Kind.ShouldBe(ManualActionKind.ScheduleRelease);

        await harness.Batch.ResumeAsync(CancellationToken.None);

        harness.Batch.Status.ShouldBe(BatchStatus.Completed);
        harness.Batch.Results[0].Outcome.ShouldBeOfType<BatchPlatformOutcome.ReleaseScheduled>();
        harness.Batch.Results[0].Warnings.ShouldNotBeEmpty();
        harness.Registry.YouTube.CallLog.Count(c => c == "ScheduleReleaseAsync").ShouldBe(1);
    }
}
