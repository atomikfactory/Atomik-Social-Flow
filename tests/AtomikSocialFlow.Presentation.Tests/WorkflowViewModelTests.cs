using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Presentation.Tests;

public sealed class WorkflowViewModelTests
{
    private sealed class TestLogger : ILogger<PrepareShortWorkflow>
    {
        public IDisposable BeginScope<TState>(TState state)
            where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
        }

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }

    private sealed class FakeAutomationRegistry(params IMobilePlatformAutomation[] automations) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform)
        {
            var match = automations.FirstOrDefault(a => a.Platform == platform);
            return match is not null
                ? Result<IMobilePlatformAutomation>.Success(match)
                : Result<IMobilePlatformAutomation>.Failure(new Error("Platform.NotRegistered", "not registered"));
        }

        public IReadOnlyList<PlatformCapabilities> All() => automations.Select(a => a.Capabilities).ToList();
    }

    private sealed class UtcZone : ILocalTimeZone
    {
        public TimeZoneInfo Zone => TimeZoneInfo.Utc;
    }

    private sealed class StubShellLauncher : IShellLauncher
    {
        public List<string> OpenedFolders { get; } = [];

        public void OpenFolder(string path) => OpenedFolders.Add(path);
    }

    private sealed class Harness
    {
        public FakeDeviceService DeviceService { get; } = new();

        public FakeSettingsStore SettingsStore { get; } = new();

        public FakePlatformAutomation Automation { get; } = new();

        public FakeWorkflowStateStore StateStore { get; } = new();

        public FakeDiagnosticsCollector Diagnostics { get; } = new();

        public FakeVideoTransferService TransferService { get; } = new();

        public FakeFileSystem FileSystem { get; } = new();

        public FakeVideoProbe VideoProbe { get; } = new();

        public FakeMusicCatalog MusicCatalog { get; } = new();

        public StubShellLauncher ShellLauncher { get; } = new();

        /// <summary>A second, Instagram-shaped automation (drafts-capable, no separate description
        /// field): registered alongside <see cref="Automation" /> (YouTube, first, so it stays the
        /// default selection) purely so the label/SaveDraft tests can switch the picker to it.</summary>
        public FakePlatformAutomation InstagramAutomation { get; } = new()
        {
            Platform = Platform.Instagram,
            Capabilities = new PlatformCapabilities(
                Platform.Instagram,
                SupportsMusicSelection: true,
                SupportsAudioMixing: true,
                SupportsTitle: true,
                SupportsDescription: false,
                SupportsDrafts: true,
                SupportsManualReview: true,
                TitleMaxLength: 2200,
                DescriptionMaxLength: 0,
                VideoConstraints: new VideoConstraints(["mp4"], TimeSpan.FromSeconds(90), 4_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true)),
        };

        public FakeAutomationRegistry Registry { get; }

        public PlatformSelectionViewModel PlatformSelection { get; }

        public DeviceViewModel Device { get; }

        public VideoViewModel Video { get; }

        public MusicViewModel Music { get; }

        public AudioMixViewModel AudioMix { get; }

        public MetadataViewModel Metadata { get; }

        public WorkflowViewModel Workflow { get; }

        public FakeClock Clock { get; } = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

        public ScheduleReleaseViewModel Schedule { get; }

        public Harness(bool youTubeSchedules = false)
        {
            if (youTubeSchedules)
            {
                Automation.Capabilities = Automation.Capabilities with { SupportsScheduledRelease = true };
            }

            Registry = new FakeAutomationRegistry(Automation, InstagramAutomation);
            PlatformSelection = new PlatformSelectionViewModel(Registry, SettingsStore);

            var workflow = new PrepareShortWorkflow(
                DeviceService, Registry, StateStore, Diagnostics, new TestLogger(), new TransferVideoUseCase(TransferService), Clock);
            var batch = new PrepareBatchWorkflow(workflow);
            var resumeUseCase = new ResumeWorkflowUseCase(StateStore, Registry, DeviceService);

            Device = new DeviceViewModel(DeviceService, SettingsStore, new ImmediateDispatcher());
            Video = new VideoViewModel(new SelectVideoUseCase(FileSystem, VideoProbe), new StubFilePicker(), PlatformSelection);
            Music = new MusicViewModel(MusicCatalog);
            AudioMix = new AudioMixViewModel(new ConfigureAudioUseCase(SettingsStore), SettingsStore);
            Metadata = new MetadataViewModel(new SetMetadataUseCase(), PlatformSelection);

            Schedule = new ScheduleReleaseViewModel(PlatformSelection, Clock, new UtcZone());
            Workflow = new WorkflowViewModel(
                workflow, batch, resumeUseCase, PlatformSelection, ShellLauncher, new ImmediateDispatcher(), Device, Video, Music, AudioMix, Metadata, Schedule);
        }

        public async Task ConnectDeviceAsync()
        {
            DeviceService.PublishDevices(FakeDevice.Pixel());
            DeviceService.Complete();
            await Device.ObserveAsync(TestContext.Current.CancellationToken);
        }

        public async Task SelectValidVideoAsync()
        {
            FileSystem.AddFile("C:\\v.mp4", 1000);
            VideoProbe.AddAsset("C:\\v.mp4", new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4"));
            await Video.AcceptDroppedPathsAsync(["C:\\v.mp4"], TestContext.Current.CancellationToken);
        }

        public async Task SelectMusicAsync()
        {
            MusicCatalog.Seed(new MusicTrack("id-1", "Atomik Circus", "My Song"));
            await Music.RefreshAsync(TestContext.Current.CancellationToken);
            Music.SelectedTrack = Music.Tracks[0];
        }

        public void EnterValidMetadata()
        {
            Metadata.Title = "My Short";
            Metadata.Description = "Description";
        }

        public async Task MakeReadyToPrepareAsync()
        {
            await ConnectDeviceAsync();
            await SelectValidVideoAsync();
            await SelectMusicAsync();
            EnterValidMetadata();
        }
    }

    private sealed class StubFilePicker : IFilePicker
    {
        public Task<string?> PickVideoFileAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
    }

    [Fact]
    public async Task PrepareBlockers_NamesEachMissingPrerequisite_AndClearsWhenReady()
    {
        var harness = new Harness();
        harness.Workflow.PrepareBlockers.ShouldBe("To prepare: connect a device · choose a valid video · enter a title");

        await harness.ConnectDeviceAsync();
        harness.Workflow.PrepareBlockers.ShouldBe("To prepare: choose a valid video · enter a title");

        await harness.SelectValidVideoAsync();
        harness.EnterValidMetadata();
        harness.Workflow.PrepareBlockers.ShouldBeNull();
    }

    [Fact]
    public async Task PrepareCommand_CanExecute_FalseUntilEverythingValid_TrueWhenSatisfied()
    {
        var harness = new Harness();
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();

        await harness.ConnectDeviceAsync();
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();

        await harness.SelectValidVideoAsync();
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();

        harness.EnterValidMetadata();
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task PrepareCommand_HappyPath_EndsReadyForReviewWithCompletionMessage()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.IsRunning.ShouldBeFalse();
        harness.Workflow.CompletionMessage.ShouldBe("Ready for review — publish manually on your phone");
        harness.Workflow.Steps.Last().Status.ShouldBe(StepStatus.Done);
        harness.Workflow.Steps.ShouldContain(s => s.Label == "Video transferred" && s.Status == StepStatus.Done);
    }

    [Fact]
    public async Task PrepareCommand_WhileRunning_CannotExecuteAgain()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.TransferService.ProgressSteps = 10;
        using var gate = new SemaphoreSlim(0);
        harness.TransferService.ContinueGate = gate;
        using var started = new SemaphoreSlim(0);
        harness.TransferService.StepReported += _ => started.Release();

        var runTask = harness.Workflow.PrepareCommand.ExecuteAsync(null);
        await started.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();

        gate.Release(10);
        await runTask;
    }

    [Fact]
    public async Task PrepareCommand_MusicNotFound_ShowsManualActionPanelWithTrackName()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", ["Crowd Noise, atomik circus"]);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeTrue();
        harness.Workflow.ManualActionTitle.ShouldBe("Select music");
        harness.Workflow.ManualActionExpectedValue.ShouldBe("Atomik Circus - My Song");
        harness.Workflow.ManualActionCandidates.ShouldBe(["Crowd Noise, atomik circus"]);
        harness.Workflow.HasManualActionCandidates.ShouldBeTrue();
    }

    [Fact]
    public async Task ContinueCommand_AfterManualMusicAction_ResumesToCompletion()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("query", []);
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        harness.Workflow.IsActionRequired.ShouldBeTrue();

        harness.Automation.MusicVerification = new MusicVerification.Verified("Atomik Circus - My Song");
        await harness.Workflow.ContinueCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeFalse();
        harness.Workflow.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task PrepareCommand_StepFailure_ShowsFailureMessageAndDiagnosticsPath()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.OpenAppFailure = new Error("Youtube.CouldNotOpen", "could not open app");
        harness.Diagnostics.BundlePath = "C:\\diag\\1";

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsFailed.ShouldBeTrue();
        harness.Workflow.FailureMessage.ShouldBe("could not open app");
        harness.Workflow.DiagnosticsPath.ShouldBe("C:\\diag\\1");
    }

    [Fact]
    public async Task PrepareCommand_DraftPromptShownFailure_ShowsActionRequiredGuidanceInsteadOfFailure()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.OpenCreatorFailure = new Error(
            "Automation.DraftPromptShown",
            "YouTube is asking whether to continue an existing draft. Enable 'discard existing drafts' in settings to let the automation choose 'Start over' automatically.");

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsDraftPromptGuidance.ShouldBeTrue();
        harness.Workflow.IsFailed.ShouldBeFalse();
        harness.Workflow.FailureMessage.ShouldNotBeNull();
        harness.Workflow.FailureMessage.ShouldContain("discard existing drafts");
    }

    [Fact]
    public async Task RetryCommand_AfterDraftPromptFailure_RerunsPrepareToCompletion()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.OpenCreatorFailure = new Error("Automation.DraftPromptShown", "message mentioning the discard existing drafts setting");
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        harness.Workflow.IsDraftPromptGuidance.ShouldBeTrue();

        harness.Automation.OpenCreatorFailure = null;
        await harness.Workflow.RetryCommand.ExecuteAsync(null);

        harness.Workflow.IsDraftPromptGuidance.ShouldBeFalse();
        harness.Workflow.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task OpenDiagnosticsFolderCommand_AfterFailure_OpensDiagnosticsPath()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.OpenAppFailure = new Error("Youtube.CouldNotOpen", "could not open app");
        harness.Diagnostics.BundlePath = "C:\\diag\\1";
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.OpenDiagnosticsFolderCommand.Execute(null);

        harness.ShellLauncher.OpenedFolders.ShouldContain("C:\\diag\\1");
    }

    // ---- A failed music step no longer stops the run (docs/plan/11, 2026-09-28) ----

    [Fact]
    public async Task PrepareCommand_MusicSelectionFails_ShowsSkippedStepsAndWarningInCompletionMessage()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.SelectMusicFailure = new Error("Selector.NotFound", "could not resolve");
        harness.Automation.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.IsFailed.ShouldBeFalse();
        harness.Workflow.Steps.ShouldContain(s => s.Key == "Workflow.Step.SelectMusic" && s.Status == StepStatus.Skipped);
        harness.Workflow.Steps.ShouldContain(s => s.Key == "Workflow.Step.SelectMusic.Done" && s.Status == StepStatus.Skipped);
        harness.Workflow.Steps.ShouldContain(s => s.Key == "Workflow.Step.ConfigureAudio" && s.Status == StepStatus.Skipped);
        harness.Workflow.Steps.Last().Status.ShouldBe(StepStatus.Done);
        harness.Workflow.CompletionMessage.ShouldContain("Music not added on YouTube");
    }

    [Fact]
    public async Task ContinueBatchCommand_SecondPlatformSkipsMusic_SectionOutcomeAndBatchSummaryMentionTheWarning()
    {
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        harness.MusicCatalog.Seed(new MusicTrack("id-1", "Atomik Circus", "My Song"));
        await harness.Music.RefreshAsync(TestContext.Current.CancellationToken);
        harness.Music.SelectedTrack = harness.Music.Tracks[0];
        harness.Registry.Instagram.SelectMusicFailure = new Error("Selector.NotFound", "could not resolve");
        harness.Registry.Instagram.LeaveMusicPickerExit = new MusicPickerExit.BackInEditor();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.Sections[0].IsCollapsed.ShouldBeTrue();
        harness.Workflow.Sections[0].OutcomeText.ShouldBe("Ready for review");
        harness.Workflow.Sections[1].IsCurrent.ShouldBeTrue();

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.Sections[1].OutcomeText!.ShouldContain("Ready for review");
        harness.Workflow.Sections[1].OutcomeText!.ShouldContain("Music not added on Instagram");
        harness.Workflow.CompletionMessage.ShouldContain("Music not added on Instagram");
    }

    [Fact]
    public async Task CancelCommand_WhilePaused_StopsRun()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.Automation.SelectMusicOutcome = new MusicSelectionOutcome.NotFound("q", []);
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        harness.Workflow.IsActionRequired.ShouldBeTrue();

        await harness.Workflow.CancelCommand.ExecuteAsync(null);

        harness.Workflow.IsRunning.ShouldBeFalse();
    }

    [Fact]
    public async Task CheckForResumableSessionAsync_NoSnapshot_ReportsNoResumableSession()
    {
        var harness = new Harness();

        var found = await harness.Workflow.CheckForResumableSessionAsync(TestContext.Current.CancellationToken);

        found.ShouldBeFalse();
        harness.Workflow.HasResumableSession.ShouldBeFalse();
    }

    [Fact]
    public async Task CheckForResumableSessionAsync_PausedSnapshotWithMatchingScreen_ReportsResumable()
    {
        var harness = new Harness();
        harness.DeviceService.PublishDevices(FakeDevice.Pixel());
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("Title", "Description", harness.Automation.Capabilities).Value;
        var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, harness.Automation.Capabilities with { SupportsMusicSelection = false }).Value;
        var pendingAction = new ManualActionRequest(ManualActionKind.SetAudioMix, "Set audio mix", "instructions", "100/30", WorkflowState.AudioConfiguration);
        harness.StateStore.Seed(new WorkflowSnapshot(
            Guid.NewGuid(), WorkflowState.AudioConfiguration, WorkflowStatus.Paused, draft, FakeDevice.DefaultSerial, null, pendingAction, DateTimeOffset.UtcNow));
        harness.Automation.DetectedScreen = new PlatformScreen("VolumeSheet", 1.0, WorkflowState.AudioConfiguration);

        var found = await harness.Workflow.CheckForResumableSessionAsync(TestContext.Current.CancellationToken);

        found.ShouldBeTrue();
        harness.Workflow.HasResumableSession.ShouldBeTrue();
        harness.Workflow.ResumeSummary.ShouldNotBeNull();
        harness.Workflow.ResumeSummary.ShouldContain("AudioConfiguration");
    }

    [Fact]
    public void BuildInitialSteps_ForYouTube_UsesYouTubeLabelsAndTitleDescriptionSteps()
    {
        var harness = new Harness();

        harness.Workflow.Steps.ShouldContain(s => s.Label == "Opening YouTube…");
        harness.Workflow.Steps.ShouldContain(s => s.Label == "Opening Shorts creator…");
        harness.Workflow.Steps.ShouldContain(s => s.Label == "Entering title…");
        harness.Workflow.Steps.ShouldContain(s => s.Label == "Entering description…");
        harness.Workflow.Steps.ShouldNotContain(s => s.Label == "Entering caption…");
        harness.Workflow.Steps.Last().Label.ShouldBe("Ready for review");
    }

    [Fact]
    public void SwitchingToInstagram_RelabelsStepsAndCollapsesTitleDescriptionIntoOneCaptionStep()
    {
        var harness = new Harness();

        harness.PlatformSelection.SelectPlatform(Platform.Instagram);

        harness.Workflow.Steps.ShouldContain(s => s.Label == "Opening Instagram…");
        harness.Workflow.Steps.ShouldContain(s => s.Label == "Opening Reels editor…");
        harness.Workflow.Steps.ShouldContain(s => s.Label == "Entering caption…");
        harness.Workflow.Steps.ShouldNotContain(s => s.Label == "Entering title…");
        harness.Workflow.Steps.ShouldNotContain(s => s.Label == "Entering description…");
    }

    [Fact]
    public void FinishSaveDraft_OnADraftsCapablePlatform_AddsSaveDraftStepAndRelabelsTheFinalRow()
    {
        var harness = new Harness();
        harness.PlatformSelection.SelectPlatform(Platform.Instagram);

        harness.PlatformSelection.Finish = RunFinish.SaveDraft;

        harness.Workflow.Steps.ShouldContain(s => s.Key == "Workflow.Step.SaveDraft" && s.Label == "Saving draft…");
        harness.Workflow.Steps.Last().Label.ShouldBe("Draft saved");
    }

    [Fact]
    public void FinishStopAtReview_KeepsTheOriginalFinalRow_NoSaveDraftStep()
    {
        var harness = new Harness();
        harness.PlatformSelection.SelectPlatform(Platform.Instagram);

        harness.Workflow.Steps.ShouldNotContain(s => s.Key == "Workflow.Step.SaveDraft");
        harness.Workflow.Steps.Last().Label.ShouldBe("Ready for review");
    }

    [Fact]
    public async Task PrepareCommand_SaveDraftOnDraftsCapablePlatform_RunsSaveDraftStepAndEndsWithDraftSavedCopy()
    {
        var harness = new Harness();
        harness.PlatformSelection.SelectPlatform(Platform.Instagram);
        harness.PlatformSelection.Finish = RunFinish.SaveDraft;
        await harness.ConnectDeviceAsync();
        await harness.SelectValidVideoAsync();
        await harness.SelectMusicAsync();
        // Instagram has no separate description field: the Title box is hidden and the Caption/Description
        // box (Metadata.Description) is used as Instagram's caption (its title, in PublishMetadata terms).
        harness.Metadata.Description = "My caption";

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.IsFailed.ShouldBeFalse();
        harness.Workflow.CompletionTitle.ShouldBe("Draft saved");
        harness.Workflow.CompletionMessage.ShouldContain("Draft saved on Instagram");
        harness.Workflow.Steps.Last().Status.ShouldBe(StepStatus.Done);
        harness.InstagramAutomation.CallLog.ShouldContain(nameof(FakePlatformAutomation.SaveDraftAsync));
    }

    // ---- Batch path: several platforms selected (docs/plan/09-tiktok-instagram.md §5.1/§5.2) ----
    // Uses MultiAutomationRegistry (tests/AtomikSocialFlow.Testing) and the real PrepareBatchWorkflow
    // over FakePlatformAutomations, exactly like Application's PrepareBatchWorkflowTests, but driven
    // through WorkflowViewModel so the per-platform Sections/bars are exercised too.

    private sealed class BatchHarness
    {
        public FakeDeviceService DeviceService { get; } = new();

        public FakeSettingsStore SettingsStore { get; } = new();

        public MultiAutomationRegistry Registry { get; } = new();

        public FakeWorkflowStateStore StateStore { get; } = new();

        public FakeDiagnosticsCollector Diagnostics { get; } = new();

        public FakeVideoTransferService TransferService { get; } = new();

        public FakeFileSystem FileSystem { get; } = new();

        public FakeVideoProbe VideoProbe { get; } = new();

        public FakeMusicCatalog MusicCatalog { get; } = new();

        public StubShellLauncher ShellLauncher { get; } = new();

        public PlatformSelectionViewModel PlatformSelection { get; }

        public DeviceViewModel Device { get; }

        public VideoViewModel Video { get; }

        public MusicViewModel Music { get; }

        public AudioMixViewModel AudioMix { get; }

        public MetadataViewModel Metadata { get; }

        public WorkflowViewModel Workflow { get; }

        public PrepareShortWorkflow Inner { get; }

        public PrepareBatchWorkflow Batch { get; }

        public FakeClock Clock { get; } = new(new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

        public ScheduleReleaseViewModel Schedule { get; }

        /// <summary>Creates the harness, optionally letting <paramref name="configureRegistry" /> tweak
        /// a platform's capabilities before <see cref="PlatformSelectionViewModel" /> snapshots them
        /// (that snapshot happens once, in this constructor, so a capabilities change must happen
        /// through here rather than by mutating <see cref="Registry" /> afterwards).</summary>
        public BatchHarness(Action<MultiAutomationRegistry>? configureRegistry = null)
        {
            configureRegistry?.Invoke(Registry);
            PlatformSelection = new PlatformSelectionViewModel(Registry, SettingsStore);
            Inner = new PrepareShortWorkflow(
                DeviceService, Registry, StateStore, Diagnostics, new TestLogger(), new TransferVideoUseCase(TransferService), Clock);
            Batch = new PrepareBatchWorkflow(Inner);
            var resumeUseCase = new ResumeWorkflowUseCase(StateStore, Registry, DeviceService);

            Device = new DeviceViewModel(DeviceService, SettingsStore, new ImmediateDispatcher());
            Video = new VideoViewModel(new SelectVideoUseCase(FileSystem, VideoProbe), new StubFilePicker(), PlatformSelection);
            Music = new MusicViewModel(MusicCatalog);
            AudioMix = new AudioMixViewModel(new ConfigureAudioUseCase(SettingsStore), SettingsStore);
            Metadata = new MetadataViewModel(new SetMetadataUseCase(), PlatformSelection);

            Schedule = new ScheduleReleaseViewModel(PlatformSelection, Clock, new UtcZone());
            Workflow = new WorkflowViewModel(
                Inner, Batch, resumeUseCase, PlatformSelection, ShellLauncher, new ImmediateDispatcher(), Device, Video, Music, AudioMix, Metadata, Schedule);
        }

        public async Task ConnectDeviceAsync()
        {
            DeviceService.PublishDevices(FakeDevice.Pixel());
            DeviceService.Complete();
            await Device.ObserveAsync(TestContext.Current.CancellationToken);
        }

        public async Task SelectValidVideoAsync()
        {
            FileSystem.AddFile("C:\\v.mp4", 1000);
            VideoProbe.AddAsset("C:\\v.mp4", new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4"));
            await Video.AcceptDroppedPathsAsync(["C:\\v.mp4"], TestContext.Current.CancellationToken);
        }

        /// <summary>Fills in a title (YouTube's) and a caption (Instagram/TikTok's, and YouTube's
        /// description) short enough to satisfy every platform in <see cref="Registry" />.</summary>
        public void EnterValidMetadataForEveryPlatform()
        {
            Metadata.Title = "My Short";
            Metadata.Description = "A caption valid for every platform";
        }

        public async Task MakeReadyToPrepareAllPlatformsAsync()
        {
            PlatformSelection.SelectAllPlatforms();
            await ConnectDeviceAsync();
            await SelectValidVideoAsync();
            EnterValidMetadataForEveryPlatform();
        }
    }

    [Fact]
    public async Task PrepareCommand_SeveralPlatformsSelected_BuildsOneSectionPerPlatformInRegistryOrder()
    {
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsBatch.ShouldBeTrue();
        harness.Workflow.Steps.ShouldBeEmpty("the flat Steps rail is unused once a batch is running");
        harness.Workflow.Sections.Select(s => s.Platform).ShouldBe([Platform.YouTube, Platform.Instagram, Platform.TikTok]);
        harness.Workflow.Sections.Select(s => s.Header).ShouldBe(["YouTube", "Instagram", "TikTok"]);
    }

    [Fact]
    public async Task PrepareCommand_ThreePlatformsStopAtReview_PausesForPublishAtEachThenCompletesWithSummary()
    {
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();
        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("YouTube");
        harness.Workflow.Sections[0].IsCurrent.ShouldBeTrue();
        harness.Workflow.Sections[0].IsCollapsed.ShouldBeFalse();
        harness.Workflow.Sections[0].Steps.ShouldAllBe(s => s.Status == StepStatus.Done);
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();
        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("Instagram");
        harness.Workflow.Sections[0].IsCollapsed.ShouldBeTrue();
        harness.Workflow.Sections[0].OutcomeText.ShouldBe("Ready for review");
        harness.Workflow.Sections[1].IsCurrent.ShouldBeTrue();

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("TikTok");
        harness.Workflow.Sections[1].IsCollapsed.ShouldBeTrue();
        harness.Workflow.Sections[2].IsCurrent.ShouldBeTrue();

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.IsAwaitingUserPublish.ShouldBeFalse();
        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.IsRunning.ShouldBeFalse();
        harness.Workflow.CompletionTitle.ShouldBe("Batch completed");
        harness.Workflow.CompletionMessage.ShouldBe("3 of 3 ready for review");
        harness.Workflow.Sections[2].IsCollapsed.ShouldBeTrue();
        harness.Workflow.Sections[2].OutcomeText.ShouldBe("Ready for review");
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public async Task PrepareCommand_WhileBatchIsRunning_PrepareCommandStaysDisabled()
    {
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsRunning.ShouldBeTrue();
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();
        harness.Workflow.PrepareBlockers!.ShouldContain("wait for the current run to finish");
    }

    [Fact]
    public async Task ContinueBatchCommand_SecondPlatformSaveDraft_NeverPausesForPublish()
    {
        var harness = new BatchHarness(registry => registry.YouTube.Capabilities = registry.YouTube.Capabilities with { SupportsDrafts = true });
        harness.PlatformSelection.Finish = RunFinish.SaveDraft;
        await harness.MakeReadyToPrepareAllPlatformsAsync();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsAwaitingUserPublish.ShouldBeFalse();
        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.CompletionMessage.ShouldBe("3 drafts saved; open each app on the phone to publish.");
        harness.Workflow.Sections.ShouldAllBe(s => s.IsCollapsed && s.OutcomeText == "Draft saved");
    }

    [Fact]
    public async Task PhoneLockedOnFirstPlatform_ShowsActionRequiredAndContinueRetriesThatPlatform()
    {
        // Field report 2026-09-23: the lock showed the "This platform failed" bar, whose Continue moved on to TikTok.
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        harness.DeviceService.IsLocked = true;

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeTrue();
        harness.Workflow.ManualActionInstructions!.ShouldContain("unlock", Case.Insensitive);
        harness.Workflow.IsAwaitingUserDecision.ShouldBeFalse();
        harness.Workflow.IsRunning.ShouldBeTrue();
        harness.Workflow.Sections[0].IsCurrent.ShouldBeTrue();

        harness.DeviceService.IsLocked = false;
        await harness.Workflow.ContinueCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeFalse();
        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();
        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("YouTube");
        harness.Workflow.Sections[0].IsCurrent.ShouldBeTrue();
        harness.Registry.Instagram.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task PrepareCommand_SinglePlatformPhoneLocked_ShowsActionRequiredNotAFailure()
    {
        var harness = new Harness();
        await harness.MakeReadyToPrepareAsync();
        harness.DeviceService.IsLocked = true;

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeTrue();
        harness.Workflow.IsFailed.ShouldBeFalse();
        harness.Workflow.IsDraftPromptGuidance.ShouldBeFalse();

        harness.DeviceService.IsLocked = false;
        await harness.Workflow.ContinueCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
    }

    [Fact]
    public async Task SkipPlatformCommand_WhileAwaitingUserPublish_RecordsSkippedAndMovesOn()
    {
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();

        await harness.Workflow.SkipPlatformCommand.ExecuteAsync(null);

        harness.Workflow.Sections[0].OutcomeText.ShouldBe("Skipped");
        harness.Workflow.Sections[1].IsCurrent.ShouldBeTrue();
        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();
        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("Instagram");
    }

    [Fact]
    public async Task SecondPlatformFails_ShowsDecisionBarWithItsMessage_ContinuePastItRecordsFailedInSummary()
    {
        var harness = new BatchHarness();
        harness.Registry.Instagram.OpenAppFailure = new Error("Instagram.CouldNotOpen", "boom");
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.IsAwaitingUserDecision.ShouldBeTrue();
        harness.Workflow.IsAwaitingUserPublish.ShouldBeFalse();
        harness.Workflow.AwaitingUserDecisionMessage.ShouldBe("boom");
        harness.Workflow.IsFailed.ShouldBeFalse("the plain failure panel is reserved for a single-platform run");

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.CompletionMessage.ShouldBe("2 of 3 ready for review");
        harness.Workflow.Sections[1].OutcomeText.ShouldBe("Failed: boom");
    }

    [Fact]
    public async Task RetryPlatformCommand_AfterFixingTheFailure_RerunsThatPlatformToReadyForReview()
    {
        var harness = new BatchHarness();
        harness.Registry.Instagram.OpenAppFailure = new Error("Instagram.CouldNotOpen", "boom");
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);
        harness.Workflow.IsAwaitingUserDecision.ShouldBeTrue();

        harness.Registry.Instagram.OpenAppFailure = null;
        await harness.Workflow.RetryPlatformCommand.ExecuteAsync(null);

        harness.Workflow.IsAwaitingUserDecision.ShouldBeFalse();
        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();
        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("Instagram");
        harness.Workflow.Sections[1].IsCurrent.ShouldBeTrue();
    }

    [Fact]
    public async Task CancelRunCommand_DuringABatch_CancelsTheWholeBatch()
    {
        var harness = new BatchHarness();
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();

        await harness.Workflow.CancelCommand.ExecuteAsync(null);

        harness.Workflow.IsRunning.ShouldBeFalse();
        harness.Workflow.IsAwaitingUserPublish.ShouldBeFalse();
        harness.Batch.Status.ShouldBe(BatchStatus.Cancelled);
    }

    // ---- FR-20 scheduled release (docs/plan/12). YouTube.SupportsScheduledRelease is switched on per harness
    // here; the engine's own step is covered by the Application tests. ----

    private static IEnumerable<ShortDraft> SavedDrafts(FakeWorkflowStateStore store) => store.SaveHistory.Select(h => h.Draft);

    private static readonly DateTimeOffset _releaseAt = new(2026, 12, 10, 21, 30, 0, TimeSpan.Zero);

    private static void PickRelease(ScheduleReleaseViewModel schedule)
    {
        schedule.IsScheduleReleaseEnabled = true;
        schedule.ReleaseDate = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero);
        schedule.ReleaseTime = new TimeSpan(21, 30, 0);
    }

    [Fact]
    public async Task PrepareCommand_ScheduleOn_BuildsTheYouTubeDraftWithScheduleReleaseAndTheInstant()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        var draft = SavedDrafts(harness.StateStore).First();
        draft.Platform.ShouldBe(Platform.YouTube);
        draft.Finish.ShouldBe(RunFinish.ScheduleRelease);
        draft.Release.ShouldNotBeNull();
        draft.Release.PublishAt.ShouldBe(_releaseAt);
    }

    [Fact]
    public async Task PrepareCommand_ScheduleOff_LeavesTheDraftAsBefore()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        var draft = SavedDrafts(harness.StateStore).First();
        draft.Finish.ShouldBe(RunFinish.StopAtReview);
        draft.Release.ShouldBeNull();
    }

    [Fact]
    public async Task PrepareCommand_ScheduleOnButYouTubeNotSelected_LeavesTheDraftAsBefore()
    {
        var harness = new Harness(youTubeSchedules: true);
        harness.PlatformSelection.SelectPlatform(Platform.Instagram);
        await harness.ConnectDeviceAsync();
        await harness.SelectValidVideoAsync();
        harness.Metadata.Description = "My caption";
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        var draft = SavedDrafts(harness.StateStore).First();
        draft.Platform.ShouldBe(Platform.Instagram);
        draft.Finish.ShouldBe(RunFinish.StopAtReview);
        draft.Release.ShouldBeNull();
    }

    [Fact]
    public async Task PrepareCommand_BatchWithScheduleOn_OnlyTheYouTubeDraftIsScheduled()
    {
        var harness = new BatchHarness(registry => registry.YouTube.Capabilities = registry.YouTube.Capabilities with { SupportsScheduledRelease = true });
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        var drafts = SavedDrafts(harness.StateStore).GroupBy(d => d.Platform).ToDictionary(g => g.Key, g => g.First());
        drafts.Keys.ShouldBe([Platform.YouTube, Platform.Instagram, Platform.TikTok], ignoreOrder: true);
        drafts[Platform.YouTube].Finish.ShouldBe(RunFinish.ScheduleRelease);
        drafts[Platform.YouTube].Release!.PublishAt.ShouldBe(_releaseAt);
        drafts[Platform.Instagram].Finish.ShouldBe(RunFinish.StopAtReview);
        drafts[Platform.Instagram].Release.ShouldBeNull();
        drafts[Platform.TikTok].Finish.ShouldBe(RunFinish.StopAtReview);
        drafts[Platform.TikTok].Release.ShouldBeNull();
    }

    [Fact]
    public async Task PrepareCommand_BatchWithSaveDraftAndSchedule_YouTubeSchedulesOthersSaveDraftsAndNothingPauses()
    {
        var harness = new BatchHarness(registry => registry.YouTube.Capabilities = registry.YouTube.Capabilities with { SupportsScheduledRelease = true, SupportsDrafts = true });
        harness.PlatformSelection.Finish = RunFinish.SaveDraft;
        await harness.MakeReadyToPrepareAllPlatformsAsync();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.IsAwaitingUserPublish.ShouldBeFalse();
        harness.Workflow.IsAwaitingUserDecision.ShouldBeFalse();
        var drafts = SavedDrafts(harness.StateStore).GroupBy(d => d.Platform).ToDictionary(g => g.Key, g => g.First());
        drafts[Platform.YouTube].Finish.ShouldBe(RunFinish.ScheduleRelease);
        drafts[Platform.Instagram].Finish.ShouldBe(RunFinish.SaveDraft);
        drafts[Platform.TikTok].Finish.ShouldBe(RunFinish.SaveDraft);
        harness.Workflow.Sections[0].OutcomeText.ShouldBe("Scheduled for Thu, Dec 10, 2026 9:30 PM");
        harness.Workflow.Sections[1].OutcomeText.ShouldBe("Draft saved");
        harness.Workflow.Sections[2].OutcomeText.ShouldBe("Draft saved");
        harness.Workflow.CompletionMessage.ShouldBe("2 drafts saved; open each app on the phone to publish. YouTube scheduled for Thu, Dec 10, 2026 9:30 PM");
    }

    [Fact]
    public async Task PrepareCommand_ReleaseNowLessThanFifteenMinutesAway_FailsBeforeAnythingRuns()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        harness.Schedule.IsScheduleReleaseEnabled = true;
        harness.Schedule.ReleaseDate = new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero);
        harness.Schedule.ReleaseTime = new TimeSpan(12, 30, 0);
        harness.Schedule.IsValid.ShouldBeTrue();
        harness.Clock.Advance(TimeSpan.FromMinutes(20)); // the user dawdled; the validation is stale

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsFailed.ShouldBeTrue();
        harness.Workflow.FailureMessage!.ShouldContain("15 minutes");
        harness.Workflow.IsRunning.ShouldBeFalse();
        harness.StateStore.SaveHistory.ShouldBeEmpty();
        harness.Automation.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task PrepareCommand_ScheduleOnWithoutADate_IsBlockedAndNamesTheReason()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeTrue();

        harness.Schedule.IsScheduleReleaseEnabled = true;

        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeFalse();
        harness.Workflow.PrepareBlockers!.ShouldContain("pick a valid release time");

        PickRelease(harness.Schedule);

        harness.Workflow.PrepareCommand.CanExecute(null).ShouldBeTrue();
        harness.Workflow.PrepareBlockers.ShouldBeNull();
    }

    [Fact]
    public void ScheduleOn_AddsAScheduleStepAndRelabelsTheFinalRowWithTheTime()
    {
        var harness = new Harness(youTubeSchedules: true);

        PickRelease(harness.Schedule);

        harness.Workflow.Steps.ShouldContain(s => s.Key == "Workflow.Step.ScheduleRelease" && s.Label == "Scheduling release…");
        harness.Workflow.Steps.Last().Label.ShouldBe("Scheduled for Thu, Dec 10, 2026 9:30 PM");

        harness.Schedule.IsScheduleReleaseEnabled = false;

        harness.Workflow.Steps.ShouldNotContain(s => s.Key == "Workflow.Step.ScheduleRelease");
        harness.Workflow.Steps.Last().Label.ShouldBe("Ready for review");
    }

    [Fact]
    public void ScheduleOn_BatchPreview_OnlyTheYouTubeSectionGetsTheScheduleStep()
    {
        var harness = new BatchHarness(registry => registry.YouTube.Capabilities = registry.YouTube.Capabilities with { SupportsScheduledRelease = true });
        harness.PlatformSelection.SelectAllPlatforms();

        PickRelease(harness.Schedule);

        harness.Workflow.Sections.Single(s => s.Platform == Platform.YouTube).Steps.ShouldContain(s => s.Key == "Workflow.Step.ScheduleRelease");
        harness.Workflow.Sections.Where(s => s.Platform != Platform.YouTube).ShouldAllBe(s => s.Steps.All(step => step.Key != "Workflow.Step.ScheduleRelease"));
    }

    [Fact]
    public async Task ReleaseScheduledCompletion_ShowsScheduledForTheChosenTime()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.OnProgress(null, new WorkflowProgress(WorkflowState.ReleaseScheduled, WorkflowStatus.Completed, "Workflow.Completed", null, DateTimeOffset.UtcNow));

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.CompletionTitle.ShouldBe("Scheduled");
        harness.Workflow.CompletionMessage.ShouldContain("Scheduled for Thu, Dec 10, 2026 9:30 PM");
        harness.Workflow.CompletionMessage.ShouldContain("YouTube");
        harness.Workflow.CompletionMessage.ShouldContain("not public");
    }

    [Fact]
    public void ScheduleReleaseManualAction_ExplainsTheAppWillNotTapUploadShortAgain()
    {
        var harness = new Harness(youTubeSchedules: true);

        harness.Workflow.ApplyManualAction(new ManualActionRequest(
            ManualActionKind.ScheduleRelease, "Check the YouTube schedule", "The schedule could not be verified.", "Dec 10, 2026, 9:30 p.m.", WorkflowState.ReadyForReview));

        harness.Workflow.IsActionRequired.ShouldBeTrue();
        harness.Workflow.IsScheduleReleaseAction.ShouldBeTrue();
        harness.Workflow.ManualActionTitle.ShouldBe("Check the YouTube schedule");
        harness.Workflow.ManualActionExpectedValue.ShouldBe("Dec 10, 2026, 9:30 p.m.");
        harness.Workflow.ManualActionNote!.ShouldContain("will not tap Upload Short again");
        harness.Workflow.ContinueButtonText.ShouldBe("I checked the phone — continue");
    }

    [Fact]
    public void OtherManualActions_KeepTheOrdinaryPanel()
    {
        var harness = new Harness(youTubeSchedules: true);

        harness.Workflow.ApplyManualAction(new ManualActionRequest(
            ManualActionKind.SelectMusic, "Pick the sound", "Pick it.", null, WorkflowState.VideoSelected));

        harness.Workflow.IsScheduleReleaseAction.ShouldBeFalse();
        harness.Workflow.ManualActionNote.ShouldBeNull();
        harness.Workflow.ContinueButtonText.ShouldBe("I did it — continue");
    }

    [Fact]
    public async Task DescribeCompletion_ReleaseScheduledWithoutWarning_SaysScheduledFor()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        var (title, message) = harness.Workflow.DescribeCompletion(WorkflowState.ReleaseScheduled, []);

        title.ShouldBe("Scheduled");
        message.ShouldStartWith("Scheduled for Thu, Dec 10, 2026 9:30 PM");
    }

    [Fact]
    public async Task DescribeCompletion_ReleaseScheduledWithWarning_DoesNotClaimScheduledAndShowsTheWarning()
    {
        // The user continued past a ScheduleRelease pause: the engine ends in ReleaseScheduled with a warning.
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        var (title, message) = harness.Workflow.DescribeCompletion(WorkflowState.ReleaseScheduled, ["Check the Short's schedule in YouTube Studio."]);

        title.ShouldNotBe("Scheduled");
        message.ShouldNotStartWith("Scheduled for");
        message.ShouldContain("not confirmed");
        message.ShouldContain("YouTube Studio");
        message.ShouldContain("Check the Short's schedule in YouTube Studio.");
    }

    [Fact]
    public async Task DescribeScheduledOutcome_BatchPlatform_ConfirmedVersusUnconfirmed()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);
        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.DescribeScheduledOutcome([]).ShouldBe("Scheduled for Thu, Dec 10, 2026 9:30 PM");
        var unconfirmed = harness.Workflow.DescribeScheduledOutcome(["warn text"]);
        unconfirmed.ShouldNotStartWith("Scheduled for");
        unconfirmed.ShouldContain("not confirmed");
        unconfirmed.ShouldContain("warn text");
    }

    // ---- End to end through the real engine with FakePlatformAutomation's scripted ReleaseOutcome ----

    [Fact]
    public async Task EndToEnd_Scheduled_ShowsScheduledForAndCallsTheReleaseOnce()
    {
        var harness = new Harness(youTubeSchedules: true);
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsFailed.ShouldBeFalse();
        harness.Workflow.IsActionRequired.ShouldBeFalse();
        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.CompletionTitle.ShouldBe("Scheduled");
        harness.Workflow.CompletionMessage.ShouldStartWith("Scheduled for Thu, Dec 10, 2026 9:30 PM");
        harness.Workflow.Steps.Last().Label.ShouldBe("Scheduled for Thu, Dec 10, 2026 9:30 PM");
        harness.Automation.CallLog.Count(c => c == nameof(FakePlatformAutomation.ScheduleReleaseAsync)).ShouldBe(1);
    }

    [Fact]
    public async Task EndToEnd_Held_PausesWithNotTappedText_ThenContinueShowsNotConfirmedNeverScheduledFor()
    {
        var harness = new Harness(youTubeSchedules: true);
        harness.Automation.ReleaseOutcome = new ReleaseOutcome.Held("read-back mismatch");
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeTrue();
        harness.Workflow.IsScheduleReleaseAction.ShouldBeTrue();
        harness.Workflow.ManualActionInstructions!.ShouldContain("NOT tapped");
        harness.Workflow.IsCompleted.ShouldBeFalse();

        await harness.Workflow.ContinueCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.CompletionTitle.ShouldNotBe("Scheduled");
        harness.Workflow.CompletionMessage.ShouldNotContain("Scheduled for");
        harness.Workflow.CompletionMessage.ShouldContain("not confirmed");
        harness.Workflow.CompletionMessage.ShouldContain("YouTube Studio");
        harness.Workflow.Steps.Last().Label.ShouldNotContain("Scheduled for");
        harness.Automation.CallLog.Count(c => c == nameof(FakePlatformAutomation.ScheduleReleaseAsync)).ShouldBe(1);
    }

    [Fact]
    public async Task EndToEnd_TappedUnconfirmed_PausesWithTappedText_ThenContinueShowsNotConfirmed()
    {
        var harness = new Harness(youTubeSchedules: true);
        harness.Automation.ReleaseOutcome = new ReleaseOutcome.TappedUnconfirmed("home not reached");
        await harness.MakeReadyToPrepareAsync();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsScheduleReleaseAction.ShouldBeTrue();
        harness.Workflow.ManualActionInstructions!.ShouldContain("WAS tapped");

        await harness.Workflow.ContinueCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.CompletionMessage.ShouldNotContain("Scheduled for");
        harness.Workflow.CompletionMessage.ShouldContain("not confirmed");
        harness.Automation.CallLog.Count(c => c == nameof(FakePlatformAutomation.ScheduleReleaseAsync)).ShouldBe(1);
    }

    [Fact]
    public async Task EndToEnd_BatchYouTubeAndTikTok_SchedulesOnlyYouTubeAndTikTokStillStopsForReview()
    {
        var harness = new BatchHarness(registry => registry.YouTube.Capabilities = registry.YouTube.Capabilities with { SupportsScheduledRelease = true });
        harness.PlatformSelection.SelectPlatform(Platform.YouTube);
        harness.PlatformSelection.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected = true;
        await harness.ConnectDeviceAsync();
        await harness.SelectValidVideoAsync();
        harness.EnterValidMetadataForEveryPlatform();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Registry.YouTube.CallLog.Count(c => c == nameof(FakePlatformAutomation.ScheduleReleaseAsync)).ShouldBe(1);
        harness.Workflow.Sections[0].OutcomeText.ShouldBe("Scheduled for Thu, Dec 10, 2026 9:30 PM");
        harness.Workflow.IsAwaitingUserPublish.ShouldBeTrue();
        harness.Workflow.AwaitingUserPublishMessage!.ShouldContain("TikTok");

        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Registry.TikTok.CallLog.ShouldNotContain(nameof(FakePlatformAutomation.ScheduleReleaseAsync));
        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.Sections[1].OutcomeText.ShouldBe("Ready for review");
        harness.Workflow.CompletionMessage.ShouldBe("1 of 2 ready for review. YouTube scheduled for Thu, Dec 10, 2026 9:30 PM");
        var drafts = SavedDrafts(harness.StateStore).GroupBy(d => d.Platform).ToDictionary(g => g.Key, g => g.First());
        drafts[Platform.TikTok].Finish.ShouldBe(RunFinish.StopAtReview);
        drafts[Platform.TikTok].Release.ShouldBeNull();
    }

    [Fact]
    public async Task EndToEnd_BatchHeldThenContinue_YouTubeSectionSaysNotConfirmed()
    {
        var harness = new BatchHarness(registry =>
        {
            registry.YouTube.Capabilities = registry.YouTube.Capabilities with { SupportsScheduledRelease = true };
            registry.YouTube.ReleaseOutcome = new ReleaseOutcome.Held("mismatch");
        });
        harness.PlatformSelection.SelectPlatform(Platform.YouTube);
        harness.PlatformSelection.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected = true;
        await harness.ConnectDeviceAsync();
        await harness.SelectValidVideoAsync();
        harness.EnterValidMetadataForEveryPlatform();
        PickRelease(harness.Schedule);

        await harness.Workflow.PrepareCommand.ExecuteAsync(null);

        harness.Workflow.IsActionRequired.ShouldBeTrue();
        harness.Workflow.IsScheduleReleaseAction.ShouldBeTrue();

        await harness.Workflow.ContinueCommand.ExecuteAsync(null);
        await harness.Workflow.ContinueBatchCommand.ExecuteAsync(null);

        harness.Workflow.IsCompleted.ShouldBeTrue();
        harness.Workflow.Sections[0].OutcomeText!.ShouldNotContain("Scheduled for");
        harness.Workflow.Sections[0].OutcomeText!.ShouldContain("not confirmed");
        harness.Workflow.CompletionMessage.ShouldNotContain("YouTube scheduled for");
        harness.Workflow.CompletionMessage.ShouldContain("not confirmed");
    }
}
