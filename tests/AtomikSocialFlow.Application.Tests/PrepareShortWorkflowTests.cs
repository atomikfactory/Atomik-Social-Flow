using System.Text.RegularExpressions;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Application.Tests;

public sealed partial class PrepareShortWorkflowTests
{
    [GeneratedRegex("publish|post|submit|upload", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenNamePattern();

    private static ShortDraft MakeDraft(PlatformCapabilities capabilities, bool withMusic)
    {
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("Title", "Description", capabilities).Value;
        MusicSelection? music = withMusic
            ? MusicSelection.Create(new MusicTrack("id-1", "Atomik Circus", "My Song"), MusicSelectionMode.Automatic)
            : null;
        return ShortDraft.Create(Platform.YouTube, video, music, AudioMix.Default, metadata, capabilities).Value;
    }

    private sealed class SingleAutomationRegistry(IMobilePlatformAutomation automation) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) =>
            platform == automation.Platform
                ? Result<IMobilePlatformAutomation>.Success(automation)
                : Result<IMobilePlatformAutomation>.Failure(new Error("Platform.NotRegistered", "not registered"));

        public IReadOnlyList<PlatformCapabilities> All() => [automation.Capabilities];
    }

    private sealed class TestLogger : ILogger<PrepareShortWorkflow>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entries.Add((logLevel, formatter(state, exception)));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class Harness
    {
        public FakeDeviceService DeviceService { get; } = new();

        public FakePlatformAutomation Automation { get; } = new();

        public FakeWorkflowStateStore StateStore { get; } = new();

        public FakeDiagnosticsCollector Diagnostics { get; } = new();

        public FakeVideoTransferService TransferService { get; } = new();

        public TestLogger Logger { get; } = new();

        public PrepareShortWorkflow Workflow { get; }

        public Harness(IScreenRotationLock? rotationLock = null)
        {
            DeviceService.PublishDevices(FakeDevice.Pixel());
            Workflow = new PrepareShortWorkflow(
                DeviceService,
                new SingleAutomationRegistry(Automation),
                StateStore,
                Diagnostics,
                Logger,
                new TransferVideoUseCase(TransferService),
                rotationLock: rotationLock);
        }

        public PrepareShortRequest MakeRequest(bool withMusic = true) =>
            new(FakeDevice.DefaultSerial, MakeDraft(Automation.Capabilities, withMusic));

        public PrepareShortRequest MakeRequest(RunFinish finish)
        {
            var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
            var metadata = PublishMetadata.Create("Title", "Description", Automation.Capabilities).Value;
            var music = MusicSelection.Create(new MusicTrack("id-1", "Atomik Circus", "My Song"), MusicSelectionMode.Automatic);
            var draft = ShortDraft.Create(Platform.YouTube, video, music, AudioMix.Default, metadata, Automation.Capabilities, finish);
            draft.IsSuccess.ShouldBeTrue(draft.IsFailure ? draft.Error.Message : string.Empty);
            return new PrepareShortRequest(FakeDevice.DefaultSerial, draft.Value);
        }
    }

    [Fact]
    public async Task RunAsync_FinishSaveDraft_OnDraftCapablePlatform_SavesTheDraftAfterReviewAndEndsInDraftSaved()
    {
        // AC-W9 (FR-13): review first, then exactly one SaveDraftAsync, never a publish.
        var harness = new Harness();
        harness.Automation.Capabilities = harness.Automation.Capabilities with { SupportsDrafts = true };

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(RunFinish.SaveDraft), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.State.ShouldBe(WorkflowState.DraftSaved);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Automation.CallLog.Count(c => c == "SaveDraftAsync").ShouldBe(1);
        harness.Automation.CallLog.IndexOf("NavigateToReviewAsync").ShouldBeLessThan(harness.Automation.CallLog.IndexOf("SaveDraftAsync"));
        harness.Automation.CallLog.ShouldNotContain(c => c.Contains("publish", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RunAsync_FinishStopAtReview_NeverCallsSaveDraft()
    {
        var harness = new Harness();
        harness.Automation.Capabilities = harness.Automation.Capabilities with { SupportsDrafts = true };

        await harness.Workflow.RunAsync(harness.MakeRequest(RunFinish.StopAtReview), null, CancellationToken.None);

        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.ShouldNotContain("SaveDraftAsync");
    }

    [Fact]
    public void ShortDraft_FinishSaveDraft_OnPlatformWithoutDrafts_IsRejectedBeforeAnyDeviceAction()
    {
        // AC-W10 (FR-13), second half.
        var harness = new Harness();
        harness.Automation.Capabilities.SupportsDrafts.ShouldBeFalse();
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("Title", "Description", harness.Automation.Capabilities).Value;

        var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, harness.Automation.Capabilities, RunFinish.SaveDraft);

        draft.IsFailure.ShouldBeTrue();
        draft.Error.Code.ShouldBe("ShortDraft.DraftsNotSupported");
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_SaveDraftUnverified_PausesWithASaveDraftActionAndNeverRetapsByItself()
    {
        // AC-W10 (FR-13), first half.
        var harness = new Harness();
        harness.Automation.Capabilities = harness.Automation.Capabilities with { SupportsDrafts = true };
        harness.Automation.DraftOutcome = new DraftOutcome.Unverified("still on the upload screen");

        await harness.Workflow.RunAsync(harness.MakeRequest(RunFinish.SaveDraft), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.SaveDraft);
        harness.Automation.CallLog.Count(c => c == "SaveDraftAsync").ShouldBe(1);

        var resumed = await harness.Workflow.ResumeAsync(CancellationToken.None);

        resumed.IsSuccess.ShouldBeTrue();
        harness.Workflow.State.ShouldBe(WorkflowState.DraftSaved);
        harness.Automation.CallLog.Count(c => c == "SaveDraftAsync").ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_RestrictsVisibility_WithoutVerifiedVisibility_PausesInsteadOfReachingReview()
    {
        // AC-W11 (FR-14, "keep it private if in doubt").
        var harness = new Harness();
        harness.Automation.Capabilities = harness.Automation.Capabilities with { RestrictsVisibility = true };
        harness.Automation.MetadataOutcome = new MetadataOutcome.Entered("Title", "Description");

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.MetadataEntry);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.SetVisibility);
        // Plan 11 D6 (2026-09-28): TikTok defaults to "Everyone" and is never mentioned here; only
        // YouTube and Instagram still restrict visibility before review.
        harness.Workflow.PendingAction!.Instructions.ShouldNotContain("TikTok");
        harness.Workflow.PendingAction!.Instructions.ShouldContain("YouTube: Private");
        harness.Workflow.PendingAction!.Instructions.ShouldContain("Instagram: Audience Close Friends");
        harness.Automation.CallLog.ShouldNotContain("NavigateToReviewAsync");
    }

    [Fact]
    public async Task RunAsync_RestrictsVisibility_WithVerifiedVisibility_ReachesReview()
    {
        var harness = new Harness();
        harness.Automation.Capabilities = harness.Automation.Capabilities with { RestrictsVisibility = true };
        harness.Automation.MetadataOutcome = new MetadataOutcome.Entered("Title", "Description", "Private");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
    }

    [Fact]
    public async Task RunAsync_HappyPath_EndsReadyForReviewCompleted()
    {
        var harness = new Harness();

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Automation.CallLog.ShouldBe([
            "OpenAppAsync", "OpenCreatorAsync", "SelectVideoAsync", "SelectMusicAsync",
            "ConfigureAudioMixAsync", "EnterMetadataAsync", "NavigateToReviewAsync",
        ]);
    }

    [Fact]
    public async Task RunAsync_NeverCallsAnythingResemblingPublish()
    {
        var harness = new Harness();

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        foreach (var call in harness.Automation.CallLog)
        {
            ForbiddenNamePattern().IsMatch(call).ShouldBeFalse($"Call '{call}' must not resemble a publish action.");
        }
    }

    [Fact]
    public async Task RunAsync_MusicNotFound_PausesWithManualActionShowingTrackName()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound(
            "query", ["Atomik Circus (2004) Trailer, Smeagol", "Crowd Noise, atomik circus"]);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
        harness.Workflow.PendingAction.ShouldNotBeNull();
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.SelectMusic);
        harness.Workflow.PendingAction.ExpectedValue.ShouldBe("Atomik Circus - My Song");
        // The user sees what the platform offered so they can tell a near-miss from "not on YouTube at all".
        harness.Workflow.PendingAction.Candidates.ShouldBe(["Atomik Circus (2004) Trailer, Smeagol", "Crowd Noise, atomik circus"]);
    }

    [Fact]
    public async Task ResumeAsync_AfterManualMusic_VerifiesThenContinuesToAudioConfiguration()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.MusicVerification = new MusicVerification.Verified("Atomik Circus - My Song");
        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
    }

    [Fact]
    public async Task ResumeAsync_WhenVerifyStillMismatches_StaysPaused()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Automation.MusicVerification = new MusicVerification.Mismatch("wrong track selected");
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
    }

    [Fact]
    public async Task RunAsync_AudioUnverified_PausesWithExpectedMixInInstructions()
    {
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Unverified("slider unreadable", null);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.AudioConfiguration);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.SetAudioMix);
        harness.Workflow.PendingAction.Instructions.ShouldContain("Original audio: 100%");
        harness.Workflow.PendingAction.Instructions.ShouldContain("Added music: 30%");
    }

    [Fact]
    public async Task RunAsync_AudioApplied_LogsVerifiedValues()
    {
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Applied(AudioMix.Default);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Logger.Entries.ShouldContain(e => e.Message.Contains("verified", StringComparison.OrdinalIgnoreCase)
            && e.Message.Contains("100", StringComparison.Ordinal)
            && e.Message.Contains("30", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_AudioUnverified_NeverLogsApplied()
    {
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Unverified("slider unreadable", null);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Logger.Entries.ShouldNotContain(e => e.Message.Contains("applied", StringComparison.OrdinalIgnoreCase));
    }

    // Gap tests (A6): AudioConfigurationStep.VerifyAsync (the resume-time re-verification path) had
    // no coverage at all — only the initial ExecuteAsync pause was exercised. These mirror the music
    // resume tests above for the audio step's three outcomes: verified, unverifiable-but-continuing,
    // and still-mismatched.
    [Fact]
    public async Task ResumeAsync_AfterAudioUnverified_VerifiedOnResume_CompletesToMetadataEntry()
    {
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Unverified("slider unreadable", null);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.AudioMixVerification = new AudioMixVerification.Verified(AudioMix.Default);
        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
    }

    [Fact]
    public async Task ResumeAsync_AfterAudioUnverified_StillUnverifiableOnResume_ContinuesOnUserConfirmation()
    {
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Unverified("slider unreadable", null);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.AudioMixVerification = new AudioMixVerification.Unverifiable("still unreadable");
        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
    }

    [Fact]
    public async Task ResumeAsync_AfterAudioUnverified_MismatchOnResume_StaysPaused()
    {
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Unverified("slider unreadable", null);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Automation.AudioMixVerification = new AudioMixVerification.Mismatch("wrong values", null);
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.AudioConfiguration);
    }

    [Fact]
    public async Task ResumeAsync_AfterMusicNotFound_UnverifiableOnResume_ContinuesOnUserConfirmation()
    {
        // MusicSelectionStep.VerifyAsync's Unverifiable branch (distinct from Verified/Mismatch,
        // both already covered above) was not exercised.
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.MusicVerification = new MusicVerification.Unverifiable("could not read selection");
        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
    }

    [Fact]
    public async Task RunAsync_MetadataPartiallyEntered_PausesWithMissingFieldsListed()
    {
        var harness = new Harness();
        harness.Automation.MetadataOutcome = new MetadataOutcome.PartiallyEntered(["title", "description"]);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.MetadataEntry);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.EnterText);
        harness.Workflow.PendingAction.Instructions.ShouldContain("title");
        harness.Workflow.PendingAction.Instructions.ShouldContain("description");
    }

    [Fact]
    public async Task RunAsync_NavigateToReviewNotReady_FailsWithNotReadyForReview()
    {
        var harness = new Harness();
        harness.Automation.ReviewReadiness = new ReviewReadiness.NotReady("Upload button not visible yet");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Workflow.NotReadyForReview");
    }

    [Fact]
    public async Task CancelAsync_DuringTransfer_StopsAndSetsCancelled()
    {
        var harness = new Harness();
        harness.TransferService.ProgressSteps = 10;
        using var continueGate = new SemaphoreSlim(0);
        harness.TransferService.ContinueGate = continueGate;
        using var started = new SemaphoreSlim(0);
        harness.TransferService.StepReported += _ => started.Release();

        var runTask = harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        await started.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await harness.Workflow.CancelAsync();
        await runTask;

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task CancelAsync_WhilePaused_SetsCancelled()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        await harness.Workflow.CancelAsync();

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
    }

    [Fact]
    public async Task ResumeAsync_AfterCancelWhilePaused_IsRefused()
    {
        // Gap test (A6): cancelling a paused run must not leave it resumable — a later Resume call
        // (e.g. a stale UI button, or a background retry) must not silently continue a run the user
        // already cancelled.
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        await harness.Workflow.CancelAsync();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Workflow.CannotResume");
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
    }

    // ---- Locked phone: ask the user to unlock, then retry the exact same step (2026-09-23) ----
    // Field report: a locked phone failed the run, and in a multi-platform batch the only way on was
    // "Continue", which skipped YouTube and moved to TikTok.

    [Fact]
    public async Task RunAsync_PhoneLockedAtStart_PausesToUnlockBeforeTouchingThePhone()
    {
        var harness = new Harness();
        harness.DeviceService.IsLocked = true;

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction.ShouldNotBeNull();
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.Workflow.PendingAction.Instructions.ShouldContain("unlock", Case.Insensitive);
        harness.Workflow.LastError.ShouldBeNull();
        harness.Diagnostics.Captures.ShouldBeEmpty();
        harness.TransferService.Calls.ShouldBeEmpty();
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResumeAsync_AfterUnlock_RetriesTheStepItWasOnAndFinishes()
    {
        var harness = new Harness();
        harness.DeviceService.IsLocked = true;
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.DeviceService.IsLocked = false;
        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.TransferService.Calls.Count.ShouldBe(1);
        harness.Automation.CallLog.Count(c => c == "OpenAppAsync").ShouldBe(1);
    }

    [Fact]
    public async Task ResumeAsync_WhilePhoneStillLocked_StaysPausedAndTouchesNothing()
    {
        var harness = new Harness();
        harness.DeviceService.IsLocked = true;
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.TransferService.Calls.ShouldBeEmpty();
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_AutomationReportsDeviceLocked_PausesInsteadOfFailingAndRetriesThatStep()
    {
        // The phone locked between the engine's own check and the automation's (OpenAppAsync checks too).
        var harness = new Harness();
        harness.Automation.OpenAppFailure = new Error("Automation.DeviceLocked", "The phone is locked (or asleep).");

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.Workflow.State.ShouldBe(WorkflowState.VideoTransferred);
        harness.Diagnostics.Captures.ShouldBeEmpty();

        harness.Automation.OpenAppFailure = null;
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.Count(c => c == "OpenAppAsync").ShouldBe(2);
        harness.TransferService.Calls.Count.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_PhoneLocksDuringAStep_PausesAndRetriesThatSameStepAfterUnlock()
    {
        // Screen timeout mid-run: the music search fails on the lock screen with an ordinary error.
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "Node not found after 3 scroll attempts");
        harness.Automation.OnCall = name =>
        {
            if (name == "SelectMusicAsync")
            {
                harness.DeviceService.IsLocked = true;
            }
        };

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
        harness.Diagnostics.Captures.ShouldBeEmpty();

        harness.Automation.OnCall = null;
        harness.Automation.SelectMusicFailure = null;
        harness.DeviceService.IsLocked = false;
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.Count(c => c == "SelectMusicAsync").ShouldBe(2);
        harness.Automation.CallLog.Count(c => c == "OpenAppAsync").ShouldBe(1);
        harness.Automation.CallLog.Count(c => c == "SelectVideoAsync").ShouldBe(1);
    }

    [Fact]
    public async Task ResumeAsync_PhoneLockedWhenVerifyingAManualAction_VerifiesThatSameActionAfterUnlock()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.SelectMusic);

        // The user picked the track on the phone, but it locked before they pressed Continue.
        harness.DeviceService.IsLocked = true;
        await harness.Workflow.ResumeAsync(CancellationToken.None);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.Automation.CallLog.ShouldNotContain("VerifyMusicSelectedAsync");

        harness.DeviceService.IsLocked = false;
        harness.Automation.MusicVerification = new MusicVerification.Verified("Atomik Circus - My Song");
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.Count(c => c == "SelectMusicAsync").ShouldBe(1);
        harness.Automation.CallLog.Count(c => c == "VerifyMusicSelectedAsync").ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_LockStateUnreadable_RunsTheStepsAnyway()
    {
        var harness = new Harness();
        harness.DeviceService.LockCheckFailure = new Error("Adb.CommandFailed", "dumpsys failed");

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
    }

    [Fact]
    public async Task RunAsync_StepFailsWithThePhoneUnlocked_StillFails()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "Node not found after 3 scroll attempts");

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Ui.NodeNotFound");
    }

    [Fact]
    public async Task RunAsync_StepFailure_CapturesDiagnosticsBeforeReportingFailed()
    {
        var harness = new Harness();
        harness.Automation.OpenAppFailure = new Error("Youtube.CouldNotOpen", "could not open app");
        harness.Diagnostics.BundlePath = "C:\\diag\\1";

        var statusesAtEachProgressEvent = new List<WorkflowStatus>();
        harness.Workflow.Progress += (_, e) => statusesAtEachProgressEvent.Add(e.Status);

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Diagnostics.Captures.Count.ShouldBe(1);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.DiagnosticsPath.ShouldBe("C:\\diag\\1");
        statusesAtEachProgressEvent.ShouldContain(WorkflowStatus.Failed);
    }

    [Fact]
    public async Task RunAsync_DeviceLostMidWorkflow_FailsWithDeviceLostCode()
    {
        var harness = new Harness();
        harness.Automation.OpenAppFailure = new Error("Adb.DeviceLost", "device disconnected");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.LastError!.Code.ShouldBe("Device.Lost");
    }

    [Fact]
    public async Task RunAsync_DeviceDisappearsMidTransfer_FailsWithDeviceLostBeforeOpeningPlatformApp()
    {
        // Gap test (A6): the transfer step runs before the platform app is ever opened, so a device
        // that disappears mid-push (FakeVideoTransferService.FailureToReturn, AC-D6/AC-T3) must map
        // to Device.Lost at the transfer step, and no IMobilePlatformAutomation member is called.
        var harness = new Harness();
        harness.TransferService.FailureToReturn = new Error("Adb.DeviceLost", "device disconnected mid-push");
        harness.TransferService.FailAtStep = 1;

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Device.Lost");
        harness.Workflow.LastError!.Step.ShouldBe(WorkflowState.VideoSelected);
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_CapabilityWithoutMusicAndAudio_SkipsThoseSteps()
    {
        var harness = new Harness();
        harness.Automation.Capabilities = harness.Automation.Capabilities with
        {
            SupportsMusicSelection = false,
            SupportsAudioMixing = false,
        };

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(withMusic: false), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.ShouldNotContain("SelectMusicAsync");
        harness.Automation.CallLog.ShouldNotContain("ConfigureAudioMixAsync");
    }

    [Fact]
    public async Task RunAsync_DraftWithoutMusic_OnMusicCapablePlatform_SkipsMusicAndAudioSteps()
    {
        // UI run 2026-09-22: "None — the video keeps its original audio" produced a draft with Music == null;
        // the music step still ran, passed the null selection to the automation and the run hung.
        var harness = new Harness();
        harness.Automation.Capabilities.SupportsMusicSelection.ShouldBeTrue();
        harness.Automation.Capabilities.SupportsAudioMixing.ShouldBeTrue();

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(withMusic: false), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Automation.CallLog.ShouldNotContain("SelectMusicAsync");
        harness.Automation.CallLog.ShouldNotContain("ConfigureAudioMixAsync");
        harness.Automation.CallLog.ShouldContain("EnterMetadataAsync");
    }

    [Fact]
    public async Task RunAsync_StepThrows_FailsTheRunInsteadOfLeavingItRunning()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicException = new InvalidOperationException("boom");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Workflow.StepCrashed");
        harness.Workflow.LastError.Message.ShouldContain("boom");
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
    }

    // ---- A failed music step no longer stops the run (docs/plan/11, 2026-09-28) ----
    // "for the searching for music and music selected, if that step failed, it should not stop the
    // workflow and move to the next step => entering caption." YouTube's own behaviour is unchanged
    // (D5): its automation never overrides LeaveMusicPickerAsync, so it keeps hitting the Unsupported
    // branch below and failing exactly as it always has.

    [Fact]
    public async Task RunAsync_MusicSelectionFails_LeavesPickerAndSkipsToMetadataEntry()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error(
            "Selector.NotFound", "Selector 'sound.searchButton' did not resolve against the current screen");
        harness.Automation.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.ShouldContain("LeaveMusicPickerAsync");
        harness.Automation.CallLog.ShouldNotContain("ConfigureAudioMixAsync");
        harness.Automation.CallLog.ShouldContain("EnterMetadataAsync");
        harness.Diagnostics.Captures.Count.ShouldBe(1);
        harness.Workflow.Warnings.Count.ShouldBe(1);
        harness.Workflow.Warnings[0].ShouldContain("Music not added on YouTube");
        harness.Workflow.Warnings[0].ShouldContain("Selector 'sound.searchButton' did not resolve against the current screen");
        harness.Workflow.Warnings[0].ShouldContain("Add \"Atomik Circus - My Song\" on the phone before publishing.");
    }

    [Fact]
    public async Task RunAsync_MusicSelectionFails_BackInEditorWithSound_WarningNamesTheSound()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Selector.NotFound", "could not resolve");
        harness.Automation.LeaveMusicPickerExit = new MusicPickerExit.BackInEditorWithSound("Drive");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.Warnings.Count.ShouldBe(1);
        harness.Workflow.Warnings[0].ShouldContain("kept the sound \"Drive\" — replace or remove it before publishing.");
    }

    [Fact]
    public async Task RunAsync_MusicSelectionFails_LeavePickerUnsupported_FailsWithOriginalErrorAndOnlyOneDiagnosticsCapture()
    {
        // YouTube's shape: LeaveMusicPickerAsync is never overridden, so its default (Unsupported) applies.
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "Node not found after 3 scroll attempts");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Ui.NodeNotFound");
        harness.Workflow.LastError.Message.ShouldBe("Node not found after 3 scroll attempts");
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
        harness.Automation.CallLog.ShouldContain("LeaveMusicPickerAsync");
        harness.Diagnostics.Captures.Count.ShouldBe(1);
        harness.Workflow.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_MusicSelectionFails_LeavePickerItselfFails_FailsWithTheOriginalMusicErrorNotThePickerError()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "original music error");
        harness.Automation.LeaveMusicPickerFailure = new Error("Automation.CouldNotLeavePicker", "back did nothing");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Ui.NodeNotFound");
        harness.Workflow.LastError.Message.ShouldBe("original music error");
        harness.Diagnostics.Captures.Count.ShouldBe(1);
        harness.Workflow.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task RunAsync_MusicSelectionFails_PhoneLocksDuringRecovery_PausesToUnlockInsteadOfSkipping()
    {
        // Distinct from AttemptAsync's own (pre-existing) lock check: the phone locks between the
        // original failure and the engine's own re-check just before it would ask the automation to
        // leave the picker (docs/plan/11, step "b").
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "Node not found");
        harness.Diagnostics.OnCapture = _ => harness.DeviceService.IsLocked = true;

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.UnlockDevice);
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
        harness.Automation.CallLog.ShouldNotContain("LeaveMusicPickerAsync");
        harness.Workflow.Warnings.ShouldBeEmpty();
        harness.Diagnostics.Captures.Count.ShouldBe(1);

        harness.Diagnostics.OnCapture = null;
        harness.Automation.SelectMusicFailure = null;
        harness.DeviceService.IsLocked = false;
        var resumed = await harness.Workflow.ResumeAsync(CancellationToken.None);

        resumed.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.Count(c => c == "SelectMusicAsync").ShouldBe(2);
    }

    [Fact]
    public async Task RunAsync_MusicSelectionFails_DeviceLost_FailsWithoutCallingLeaveMusicPicker()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Adb.DeviceLost", "device disconnected");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Device.Lost");
        harness.Automation.CallLog.ShouldNotContain("LeaveMusicPickerAsync");
        harness.Diagnostics.Captures.Count.ShouldBe(1);
        harness.Workflow.Warnings.ShouldBeEmpty();
    }

    // ---- Coordinator follow-up: LeaveMusicPickerAsync must never crash the run (2026-09-28) ----
    // TryContinueAfterMusicFailureAsync runs inside ApplyOutcomeAsync, outside AttemptAsync's own
    // try/catch — a throwing platform implementation (a bug) or a cancellation while the recovery is
    // mid-flight would otherwise escape PumpAsync/ResumeAsync uncaught: the exact class of bug that
    // once left the UI on "Running" forever (UI run 2026-09-22).

    [Fact]
    public async Task RunAsync_LeaveMusicPickerThrows_FailsWithOriginalErrorInsteadOfThrowing()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "original music error");
        harness.Automation.LeaveMusicPickerException = new InvalidOperationException("platform bug");

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Ui.NodeNotFound");
        harness.Workflow.LastError.Message.ShouldBe("original music error");
        harness.Workflow.State.ShouldBe(WorkflowState.MusicSelection);
        harness.Diagnostics.Captures.Count.ShouldBe(1);
        harness.Workflow.Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task ResumeAsync_VerifyMusicFailsThenLeaveMusicPickerThrows_FailsWithOriginalErrorInsteadOfThrowing()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.VerifyMusicFailure = new Error("Ui.NodeNotFound", "original music error");
        harness.Automation.LeaveMusicPickerException = new InvalidOperationException("platform bug");

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Failed);
        harness.Workflow.LastError!.Code.ShouldBe("Ui.NodeNotFound");
        harness.Workflow.LastError.Message.ShouldBe("original music error");
        harness.Diagnostics.Captures.Count.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_CancelledWhileLeaveMusicPickerRuns_EndsCancelledInsteadOfThrowing()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Ui.NodeNotFound", "original music error");
        harness.Automation.LeaveMusicPickerException = new OperationCanceledException();
        var events = new List<WorkflowProgress>();
        harness.Workflow.Progress += (_, e) => events.Add(e);

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
        events.ShouldContain(e => e.Status == WorkflowStatus.Cancelled);
        var savedSnapshot = (await harness.StateStore.LoadLatestAsync(CancellationToken.None)).Value;
        savedSnapshot!.Status.ShouldBe(WorkflowStatus.Cancelled);
    }

    [Fact]
    public async Task ResumeAsync_VerifyMusicFailsThenCancelledWhileLeaveMusicPickerRuns_EndsCancelledInsteadOfThrowing()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.VerifyMusicFailure = new Error("Ui.NodeNotFound", "original music error");
        harness.Automation.LeaveMusicPickerException = new OperationCanceledException();

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Cancelled);
    }

    [Fact]
    public async Task ResumeAsync_VerifyMusicFailsAfterManualSelectMusicPause_SkipsToMetadataEntry()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.SelectMusic);

        harness.Automation.VerifyMusicFailure = new Error("Ui.NodeNotFound", "picker closed unexpectedly");
        harness.Automation.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();

        var result = await harness.Workflow.ResumeAsync(CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Automation.CallLog.ShouldNotContain("ConfigureAudioMixAsync");
        harness.Workflow.Warnings.Count.ShouldBe(1);
    }

    [Fact]
    public async Task RunAsync_MusicStepThrows_SkipsToMetadataEntryInsteadOfFailingTheRun()
    {
        var harness = new Harness();
        harness.Automation.SelectMusicException = new InvalidOperationException("boom");
        harness.Automation.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();

        var result = await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.Message : string.Empty);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
        harness.Workflow.Warnings.ShouldHaveSingleItem();
        harness.Workflow.Warnings[0].ShouldContain("boom");
    }

    [Fact]
    public async Task ResumeAsync_AudioMixUnverifiableOnResume_CompletedWithWarningMessageIsRecordedInWarnings()
    {
        // Item 3: StepOutcome.CompletedWithWarning messages (e.g. AudioConfigurationStep's VerifyAsync
        // continuing on an unverifiable mix) were dropped silently before docs/plan/11; they now flow
        // into the same Warnings list.
        var harness = new Harness();
        harness.Automation.ConfigureAudioMixOutcome = new AudioMixOutcome.Unverified("slider unreadable", null);
        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.AudioMixVerification = new AudioMixVerification.Unverifiable("still unreadable");
        await harness.Workflow.ResumeAsync(CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.Warnings.ShouldContain(w => w.Contains("Audio mix could not be verified"));
    }

    [Fact]
    public async Task RunAsync_MusicSkipThenMetadataPartiallyEntered_PausesAndResumesNormally()
    {
        // Item 4: a snapshot saved right after the skip (State = MetadataEntry) still supports the
        // ordinary MetadataEntry pause/resume path (unaffected by how MusicSelection was left).
        var harness = new Harness();
        harness.Automation.SelectMusicFailure = new Error("Selector.NotFound", "could not resolve");
        harness.Automation.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();
        harness.Automation.MetadataOutcome = new MetadataOutcome.PartiallyEntered(["title"]);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        harness.Workflow.Status.ShouldBe(WorkflowStatus.Paused);
        harness.Workflow.State.ShouldBe(WorkflowState.MetadataEntry);
        harness.Workflow.PendingAction!.Kind.ShouldBe(ManualActionKind.EnterText);
        var savedSnapshot = (await harness.StateStore.LoadLatestAsync(CancellationToken.None)).Value;
        savedSnapshot!.State.ShouldBe(WorkflowState.MetadataEntry);
        savedSnapshot.Status.ShouldBe(WorkflowStatus.Paused);

        harness.Automation.MetadataOutcome = new MetadataOutcome.Entered("Title", "Description");
        var resumed = await harness.Workflow.ResumeAsync(CancellationToken.None);

        resumed.IsSuccess.ShouldBeTrue();
        harness.Workflow.Status.ShouldBe(WorkflowStatus.Completed);
        harness.Workflow.State.ShouldBe(WorkflowState.ReadyForReview);
    }

    [Fact]
    public async Task RunAsync_Progress_EmitsOneOutcomeEventPerStep()
    {
        var harness = new Harness();
        var events = new List<WorkflowProgress>();
        harness.Workflow.Progress += (_, e) => events.Add(e);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        var outcomeEvents = events.Where(e => e.Message != "Started").ToList();
        outcomeEvents.Count.ShouldBe(7);
        outcomeEvents[^1].Status.ShouldBe(WorkflowStatus.Completed);
    }

    [Fact]
    public async Task RunAsync_Progress_EmitsStartedEventBeforeEachStepCompletes()
    {
        var harness = new Harness();
        var events = new List<WorkflowProgress>();
        harness.Workflow.Progress += (_, e) => events.Add(e);

        await harness.Workflow.RunAsync(harness.MakeRequest(), null, CancellationToken.None);

        var startedEvents = events.Where(e => e.Message == "Started").ToList();
        startedEvents.Count.ShouldBe(7);
        startedEvents.ShouldAllBe(e => e.Status == WorkflowStatus.Running);

        foreach (var started in startedEvents)
        {
            var startedIndex = events.IndexOf(started);
            var completedIndex = events.FindIndex(startedIndex + 1, e => e.StepLabelKey == started.StepLabelKey && e.Message != "Started");
            completedIndex.ShouldBeGreaterThan(startedIndex);
        }
    }
}
