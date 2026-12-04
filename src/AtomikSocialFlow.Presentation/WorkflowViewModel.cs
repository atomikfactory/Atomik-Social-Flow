using System.Collections.ObjectModel;
using System.ComponentModel;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Drives the "Prepare Short" progress list, the ACTION REQUIRED panel, and the failure
/// panel, from <see cref="PrepareShortWorkflow" />'s <see cref="PrepareShortWorkflow.Progress" />
/// event (AC-W1, AC-W3, AC-W4, AC-W6) for a single selected platform, and from
/// <see cref="PrepareBatchWorkflow" />'s <see cref="PrepareBatchWorkflow.Progress" /> event
/// (docs/plan/09-tiktok-instagram.md §5.1/§5.2) when several platforms are selected: one
/// <see cref="ShortDraft" /> per platform, run one at a time, each with its own
/// <see cref="PlatformSectionViewModel" /> in <see cref="Sections" />. Never publishes, except a YouTube Short the user scheduled (FR-20), which the engine submits as
/// scheduled after verifying the time; every other run stops at "Ready for review" and its Prepare command's guard requires a connected device, a valid video, and
/// valid metadata.</summary>
public sealed partial class WorkflowViewModel : ObservableObject
{
    /// <summary>Step-label keys, in the order <see cref="PrepareShortWorkflow" /> executes them.
    /// Kept in sync with <c>WorkflowSteps.cs</c> and the two UI-only milestones ("device connected",
    /// "video selected") that happen before a run starts.</summary>
    private const string KeyDeviceConnected = "Ui.DeviceConnected";
    private const string KeyVideoSelected = "Ui.VideoSelected";
    private const string KeyTransfer = "Workflow.Step.Transfer";
    private const string KeyTransferDone = "Workflow.Step.Transfer.Done";
    private const string KeyOpenApp = "Workflow.Step.OpenApp";
    private const string KeyOpenCreator = "Workflow.Step.OpenCreator";
    private const string KeySelectVideoInPlatform = "Workflow.Step.SelectVideoInPlatform";
    private const string KeySelectMusic = "Workflow.Step.SelectMusic";
    private const string KeySelectMusicDone = "Workflow.Step.SelectMusic.Done";
    private const string KeyConfigureAudio = "Workflow.Step.ConfigureAudio";
    private const string KeyEnterTitle = "Workflow.Step.EnterMetadata.Title";
    private const string KeyEnterDescription = "Workflow.Step.EnterMetadata.Description";
    private const string KeyEnterCaption = "Workflow.Step.EnterMetadata.Caption";
    private const string KeySaveDraft = "Workflow.Step.SaveDraft";
    private const string KeyScheduleRelease = "Workflow.Step.ScheduleRelease";
    private const string KeyReadyForReview = "Workflow.Completed";

    /// <summary>The error code the YouTube automation reports when it stops because YouTube is
    /// showing its "Continue your draft video?" prompt and the "discard existing drafts" setting is
    /// off. Shown as ACTION REQUIRED guidance (with a Retry button) instead of a plain failure,
    /// because the error message already tells the user exactly what to do on the phone.</summary>
    private const string DraftPromptShownErrorCode = "Automation.DraftPromptShown";

    private readonly PrepareShortWorkflow _workflow;
    private readonly PrepareBatchWorkflow _batch;
    private readonly ResumeWorkflowUseCase _resumeWorkflowUseCase;
    private readonly PlatformSelectionViewModel _platformSelection;
    private readonly IShellLauncher _shellLauncher;
    private readonly IDispatcher _dispatcher;
    private readonly DeviceViewModel _device;
    private readonly VideoViewModel _video;
    private readonly MusicViewModel _music;
    private readonly AudioMixViewModel _audioMix;
    private readonly MetadataViewModel _metadata;
    private readonly ScheduleReleaseViewModel _schedule;

    /// <summary>The release time ("Thu, Dec 10, 2026 9:30 PM", PC time zone) of the in-flight (or last) run's
    /// scheduled YouTube release, captured at <see cref="PrepareCommand" /> time; null when that run had none.</summary>
    private string? _runReleaseText;

    /// <summary>The section index the in-flight batch's inner progress events apply to (docs/plan/09
    /// §5.1); -1 outside a batch run.</summary>
    private int _currentSectionIndex = -1;

    /// <summary>The platform the in-flight (or last) run targets, captured at <see cref="PrepareCommand" />
    /// time so the completion/manual-action copy names the platform that actually ran even if the
    /// picker's current selection has since moved on.</summary>
    private Platform _runningPlatform = Platform.YouTube;

    /// <summary>Creates the view model, wiring the Prepare command's guard to the child view
    /// models it composes a <see cref="ShortDraft" /> from.</summary>
    public WorkflowViewModel(
        PrepareShortWorkflow workflow,
        PrepareBatchWorkflow batch,
        ResumeWorkflowUseCase resumeWorkflowUseCase,
        PlatformSelectionViewModel platformSelection,
        IShellLauncher shellLauncher,
        IDispatcher dispatcher,
        DeviceViewModel device,
        VideoViewModel video,
        MusicViewModel music,
        AudioMixViewModel audioMix,
        MetadataViewModel metadata,
        ScheduleReleaseViewModel schedule)
    {
        _workflow = workflow;
        _batch = batch;
        _resumeWorkflowUseCase = resumeWorkflowUseCase;
        _platformSelection = platformSelection;
        _shellLauncher = shellLauncher;
        _dispatcher = dispatcher;
        _device = device;
        _video = video;
        _music = music;
        _audioMix = audioMix;
        _metadata = metadata;
        _schedule = schedule;

        _workflow.Progress += OnProgress;
        _batch.Progress += OnBatchProgress;
        _device.PropertyChanged += (_, e) => RaiseCanExecuteChangedFor(e.PropertyName, nameof(DeviceViewModel.IsConnected));
        _video.PropertyChanged += (_, e) => RaiseCanExecuteChangedFor(e.PropertyName, nameof(VideoViewModel.IsValid));
        _metadata.PropertyChanged += (_, e) => RaiseCanExecuteChangedFor(e.PropertyName, nameof(MetadataViewModel.IsValid));
        _platformSelection.PropertyChanged += OnPlatformSelectionChanged;
        _schedule.PropertyChanged += OnScheduleChanged;

        BuildInitialSteps();
        UpdatePrepareBlockers();
    }

    /// <summary>Rebuilds the (not-yet-running) progress rail's labels so the preview reflects the
    /// currently selected platform(s), finish choice and music (the actual run always rebuilds again
    /// from the selection captured at that moment).</summary>
    private void OnPlatformSelectionChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsRunning)
        {
            BuildInitialSteps();
        }
    }

    /// <summary>The schedule toggle, date or time changed: the preview rail shows (or drops) the schedule step
    /// and Prepare is enabled or blocked by the schedule's validity.</summary>
    private void OnScheduleChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!IsRunning)
        {
            BuildInitialSteps();
        }

        PrepareCommand.NotifyCanExecuteChanged();
        UpdatePrepareBlockers();
    }

    /// <summary>The completed bar's title and message for a single-platform run that ended in
    /// <paramref name="state" />. A <see cref="WorkflowState.ReleaseScheduled" /> run that carries a warning was
    /// continued after a <see cref="ManualActionKind.ScheduleRelease" /> pause: the schedule was never verified
    /// by the app, so it is not reported as "Scheduled for ...".</summary>
    internal (string Title, string Message) DescribeCompletion(WorkflowState state, IReadOnlyList<string> warnings)
    {
        switch (state)
        {
            case WorkflowState.DraftSaved:
                return ("Draft saved", AppendWarnings($"Draft saved on {RunningPlatformName} — open the app on the phone to publish it", warnings));
            case WorkflowState.ReleaseScheduled when warnings.Count == 0:
                return ("Scheduled", $"Scheduled for {_runReleaseText} on {RunningPlatformName} — the Short stays not public until then");
            case WorkflowState.ReleaseScheduled:
                return (
                    "Check the schedule",
                    AppendWarnings($"The release for {_runReleaseText} on {RunningPlatformName} was not confirmed by the app — check YouTube Studio.", warnings));
            default:
                return ("Ready for review", AppendWarnings("Ready for review — publish manually on your phone", warnings));
        }
    }

    /// <summary>A batch platform's "scheduled" text: "Scheduled for ..." when the engine confirmed it, otherwise
    /// (the user continued past a schedule pause) a not-confirmed note followed by the warnings.</summary>
    internal string DescribeScheduledOutcome(IReadOnlyList<string> warnings) =>
        warnings.Count == 0
            ? $"Scheduled for {_runReleaseText}"
            : AppendWarnings($"Schedule not confirmed (check YouTube Studio) for {_runReleaseText}.", warnings);

    /// <summary>The platform the current/last run targets, for platform-aware run-time copy (the
    /// ACTION REQUIRED panel's "&lt;Platform&gt; offered:" text).</summary>
    public string RunningPlatformName => PlatformDisplay.Name(_runningPlatform);

    /// <summary>The ordered progress rows shown in the UI for a single-platform run. Unused (and
    /// left empty) while <see cref="IsBatch" /> is true; use <see cref="Sections" /> instead.</summary>
    public ObservableCollection<WorkflowStepInfo> Steps { get; } = [];

    /// <summary>One entry per selected platform when several are selected (docs/plan/09 §5.1): each
    /// section holds that platform's own step rail, built the same way as <see cref="Steps" />. Empty
    /// while <see cref="IsBatch" /> is false.</summary>
    public ObservableCollection<PlatformSectionViewModel> Sections { get; } = [];

    /// <summary>True when several platforms are selected, so the run drives <see cref="Sections" />
    /// through <see cref="PrepareBatchWorkflow" /> instead of the single-platform <see cref="Steps" />
    /// rail.</summary>
    [ObservableProperty]
    private bool _isBatch;

    private DateTime? _runStartedUtc;

    /// <summary>"Running for m:ss" while a run is in progress, "Took m:ss" once it ended, null before the first run.</summary>
    [ObservableProperty]
    private string? _elapsedText;

    /// <summary>The label of the step currently running, for the compact header of the Prepare card.</summary>
    public string? CurrentStepLabel => CurrentTargetSteps.FirstOrDefault(s => s.Status is StepStatus.Running or StepStatus.ActionRequired)?.Label;

    private void UpdateElapsed()
    {
        if (_runStartedUtc is not { } started)
        {
            return;
        }

        var elapsed = DateTime.UtcNow - started;
        var text = $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";
        ElapsedText = IsRunning ? $"Running for {text}" : $"Took {text}";
        OnPropertyChanged(nameof(CurrentStepLabel));
    }

    [ObservableProperty]
    private double _transferPercent;

    [ObservableProperty]
    private bool _isRunning;

    [ObservableProperty]
    private bool _isActionRequired;

    [ObservableProperty]
    private string? _manualActionTitle;

    [ObservableProperty]
    private string? _manualActionInstructions;

    [ObservableProperty]
    private string? _manualActionExpectedValue;

    /// <summary>What the platform offered when it could not choose automatically (e.g. sound search rows); empty when not applicable.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasManualActionCandidates))]
    private IReadOnlyList<string> _manualActionCandidates = [];

    /// <summary>True when <see cref="ManualActionCandidates" /> has entries to show.</summary>
    public bool HasManualActionCandidates => ManualActionCandidates.Count > 0;

    /// <summary>True while the ACTION REQUIRED panel is for <see cref="ManualActionKind.ScheduleRelease" />
    /// (FR-20): the schedule could not be set or verified, so the panel adds <see cref="ManualActionNote" />
    /// and relabels its Continue button.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ContinueButtonText))]
    private bool _isScheduleReleaseAction;

    /// <summary>Extra panel text for a schedule-release pause; null for every other action.</summary>
    [ObservableProperty]
    private string? _manualActionNote;

    /// <summary>The ACTION REQUIRED panel's Continue button label.</summary>
    public string ContinueButtonText => IsScheduleReleaseAction ? "I checked the phone — continue" : "I did it — continue";

    /// <summary>Fills the ACTION REQUIRED panel from the engine's pending manual action.</summary>
    internal void ApplyManualAction(ManualActionRequest? action)
    {
        IsActionRequired = true;
        IsAwaitingUserPublish = false;
        IsAwaitingUserDecision = false;
        ManualActionTitle = action?.Title;
        ManualActionInstructions = action?.Instructions;
        ManualActionExpectedValue = action?.ExpectedValue;
        ManualActionCandidates = action?.Candidates ?? [];
        IsScheduleReleaseAction = action?.Kind == ManualActionKind.ScheduleRelease;
        ManualActionNote = IsScheduleReleaseAction
            ? "The app will not tap Upload Short again. Check the schedule on the phone (and in YouTube Studio) and finish it by hand if needed; Continue only re-checks, it never taps the final button."
            : null;
    }

    [ObservableProperty]
    private bool _isFailed;

    /// <summary>True when the run stopped on <see cref="DraftPromptShownErrorCode" />: shown as
    /// ACTION REQUIRED guidance with a Retry button rather than the plain failure panel.</summary>
    [ObservableProperty]
    private bool _isDraftPromptGuidance;

    [ObservableProperty]
    private string? _failureMessage;

    [ObservableProperty]
    private string? _diagnosticsPath;

    [ObservableProperty]
    private bool _isCompleted;

    /// <summary>The completed bar's title: "Ready for review", "Draft saved" (single-platform
    /// <see cref="RunFinish.SaveDraft" />), or "Batch completed" (several platforms).</summary>
    [ObservableProperty]
    private string _completionTitle = "Ready for review";

    [ObservableProperty]
    private string _completionMessage = string.Empty;

    /// <summary>True once a batch platform reaches <c>ReadyForReview</c> and the batch is waiting for
    /// the user to publish it by hand and press Continue (or Skip it), docs/plan/09 §5.1.</summary>
    [ObservableProperty]
    private bool _isAwaitingUserPublish;

    /// <summary>The success bar's message while <see cref="IsAwaitingUserPublish" /> is true.</summary>
    [ObservableProperty]
    private string? _awaitingUserPublishMessage;

    /// <summary>True once a batch platform's run fails and the batch is waiting for the user to
    /// Continue, Retry, or Cancel (docs/plan/09 §5.1).</summary>
    [ObservableProperty]
    private bool _isAwaitingUserDecision;

    /// <summary>The error bar's message while <see cref="IsAwaitingUserDecision" /> is true.</summary>
    [ObservableProperty]
    private string? _awaitingUserDecisionMessage;

    /// <summary>True once <see cref="CheckForResumableSessionAsync" /> found a paused snapshot
    /// whose current screen still matches.</summary>
    public bool HasResumableSession { get; private set; }

    /// <summary>A human summary of the resumable session, when <see cref="HasResumableSession" /> is true.</summary>
    public string? ResumeSummary { get; private set; }

    /// <summary>Starts a "Prepare Short" run from the video/music/audio/metadata currently entered:
    /// the single-platform path when exactly one platform is selected, or a batch — one draft per
    /// selected platform — otherwise (docs/plan/09 §5.1/§5.2).</summary>
    [RelayCommand(CanExecute = nameof(CanPrepare))]
    private async Task PrepareAsync(CancellationToken cancellationToken)
    {
        if (_device.SelectedDevice is not { } device || _video.Asset is not { } asset)
        {
            return;
        }

        // FR-20: the schedule is re-evaluated here, against the clock now, not only when it was picked.
        var scheduleResult = _schedule.CreateSchedule();
        if (scheduleResult is { IsFailure: true } invalid)
        {
            IsFailed = true;
            FailureMessage = invalid.Error.Message;
            _schedule.Refresh();
            return;
        }

        var release = scheduleResult is { } created ? created.Value : null;
        _runReleaseText = release is null ? null : _schedule.FormatLocal(release.PublishAt);

        var selectedPlatforms = _platformSelection.SelectedPlatforms;
        if (selectedPlatforms.Count <= 1)
        {
            await PrepareSingleAsync(device, asset, release, cancellationToken);
        }
        else
        {
            await PrepareBatchAsync(device, asset, selectedPlatforms, release, cancellationToken);
        }
    }

    private async Task PrepareSingleAsync(DeviceInfo device, VideoAsset asset, ReleaseSchedule? release, CancellationToken cancellationToken)
    {
        var capabilities = _platformSelection.SelectedCapabilities;
        var metadata = _metadata.BuildFor(capabilities);
        if (metadata is null)
        {
            return;
        }

        var platform = _platformSelection.SelectedPlatform;
        MusicSelection? music = _music.SelectedTrack is { } track
            ? MusicSelection.Create(track, MusicSelectionMode.Automatic)
            : null;

        var finish = _schedule.FinishFor(platform);
        var draftResult = ShortDraft.Create(platform, asset, music, _audioMix.ToAudioMix(), metadata, capabilities, finish, finish == RunFinish.ScheduleRelease ? release : null);
        if (draftResult.IsFailure)
        {
            IsFailed = true;
            FailureMessage = draftResult.Error.Message;
            return;
        }

        _runningPlatform = platform;
        OnPropertyChanged(nameof(RunningPlatformName));
        IsBatch = false;
        _currentSectionIndex = -1;
        BuildInitialSteps();
        var firstPending = Steps.FirstOrDefault(s => s.Status == StepStatus.Pending);
        firstPending?.Status = StepStatus.Running;

        BeginRun();

        var progress = new Progress<TransferProgress>(p => _dispatcher.RunOnUi(() => TransferPercent = p.PercentComplete));
        await _workflow.RunAsync(new PrepareShortRequest(device.Serial, draftResult.Value), progress, cancellationToken);
    }

    /// <summary>Builds one <see cref="ShortDraft" /> per selected platform — shared video, music,
    /// audio mix and <see cref="RunFinish" /> (except that, with a schedule on, only YouTube's draft finishes with
    /// <see cref="RunFinish.ScheduleRelease" />; FR-20), metadata shaped for each platform via
    /// <see cref="MetadataViewModel.BuildFor" /> — and runs them through <see cref="PrepareBatchWorkflow" />
    /// one at a time (docs/plan/09 §5.1/§5.2). A platform that does not support music selection never
    /// gets the shared track, even when one is chosen.</summary>
    private async Task PrepareBatchAsync(DeviceInfo device, VideoAsset asset, IReadOnlyList<Platform> platforms, ReleaseSchedule? release, CancellationToken cancellationToken)
    {
        var capabilitiesList = _platformSelection.SelectedCapabilitiesList;
        MusicSelection? sharedMusic = _music.SelectedTrack is { } track
            ? MusicSelection.Create(track, MusicSelectionMode.Automatic)
            : null;

        var drafts = new List<ShortDraft>(platforms.Count);
        for (var i = 0; i < platforms.Count; i++)
        {
            var capabilities = capabilitiesList[i];
            var metadata = _metadata.BuildFor(capabilities);
            if (metadata is null)
            {
                return;
            }

            var music = capabilities.SupportsMusicSelection ? sharedMusic : null;
            var finish = _schedule.FinishFor(platforms[i]);
            var draftResult = ShortDraft.Create(platforms[i], asset, music, _audioMix.ToAudioMix(), metadata, capabilities, finish, finish == RunFinish.ScheduleRelease ? release : null);
            if (draftResult.IsFailure)
            {
                IsFailed = true;
                FailureMessage = draftResult.Error.Message;
                return;
            }

            drafts.Add(draftResult.Value);
        }

        _runningPlatform = drafts[0].Platform;
        OnPropertyChanged(nameof(RunningPlatformName));
        IsBatch = true;
        _currentSectionIndex = -1;
        BuildSectionsPreview();

        BeginRun();

        var progress = new Progress<TransferProgress>(p => _dispatcher.RunOnUi(() => TransferPercent = p.PercentComplete));
        await _batch.RunAsync(new PrepareBatchRequest(device.Serial, drafts), progress, cancellationToken);
    }

    /// <summary>Resets every run-scoped flag and starts the elapsed timer; shared by the
    /// single-platform and batch Prepare paths.</summary>
    private void BeginRun()
    {
        IsRunning = true;
        IsFailed = false;
        IsDraftPromptGuidance = false;
        IsCompleted = false;
        IsActionRequired = false;
        IsAwaitingUserPublish = false;
        IsAwaitingUserDecision = false;
        _runStartedUtc = DateTime.UtcNow;
        UpdateElapsed();
    }

    private bool CanPrepare() => _device.IsConnected && _video.IsValid && _metadata.IsValid && _schedule.IsValid && !IsRunning;

    /// <summary>Why <see cref="PrepareCommand" /> is disabled, as one line the UI shows under the
    /// button ("To prepare: connect a device · choose a valid video · enter a title"), or null when
    /// it can run. Mirrors <see cref="CanPrepare" /> exactly.</summary>
    public string? PrepareBlockers { get; private set; }

    private void UpdatePrepareBlockers()
    {
        var missing = new List<string>(4);
        if (!_device.IsConnected)
        {
            missing.Add("connect a device");
        }

        if (!_video.IsValid)
        {
            missing.Add("choose a valid video");
        }

        if (!_metadata.IsValid)
        {
            missing.Add("enter a title");
        }

        if (!_schedule.IsValid)
        {
            missing.Add("pick a valid release time");
        }

        if (IsRunning)
        {
            missing.Add("wait for the current run to finish");
        }

        var text = missing.Count == 0 ? null : "To prepare: " + string.Join(" · ", missing);
        if (!string.Equals(text, PrepareBlockers, StringComparison.Ordinal))
        {
            PrepareBlockers = text;
            OnPropertyChanged(nameof(PrepareBlockers));
        }
    }

    partial void OnIsRunningChanged(bool value)
    {
        PrepareCommand.NotifyCanExecuteChanged();
        UpdatePrepareBlockers();
    }

    /// <summary>Re-verifies the pending manual action and continues the run: forwards to
    /// <see cref="PrepareBatchWorkflow.ResumeAsync" /> during a batch (so the batch loop keeps driving
    /// the remaining platforms) or to the inner <see cref="PrepareShortWorkflow.ResumeAsync" /> for a
    /// single-platform run.</summary>
    [RelayCommand]
    private async Task ContinueAsync(CancellationToken cancellationToken)
    {
        if (IsBatch)
        {
            await _batch.ResumeAsync(cancellationToken);
        }
        else
        {
            await _workflow.ResumeAsync(cancellationToken);
        }
    }

    /// <summary>Cancels the run (the whole batch, when one is in progress).</summary>
    [RelayCommand]
    private async Task CancelAsync()
    {
        if (IsBatch)
        {
            await _batch.CancelAsync();
        }
        else
        {
            await _workflow.CancelAsync();
        }
    }

    /// <summary>Moves the batch on to the next platform after the current one reached
    /// "ready for review" or failed (docs/plan/09 §5.1).</summary>
    [RelayCommand]
    private async Task ContinueBatchAsync(CancellationToken cancellationToken) => await _batch.ContinueAsync(cancellationToken);

    /// <summary>Skips the current batch platform.</summary>
    [RelayCommand]
    private async Task SkipPlatformAsync(CancellationToken cancellationToken) => await _batch.SkipCurrentAsync(cancellationToken);

    /// <summary>Re-runs the current batch platform's draft from scratch after it failed.</summary>
    [RelayCommand]
    private async Task RetryPlatformAsync(CancellationToken cancellationToken) => await _batch.RetryCurrentAsync(cancellationToken);

    /// <summary>Re-runs Prepare after an <see cref="IsDraftPromptGuidance" /> stop (the user has
    /// resolved YouTube's draft prompt on the phone, or turned on the "discard existing drafts"
    /// setting, and wants the automation to try again from the start).</summary>
    [RelayCommand]
    private async Task RetryAsync() => await PrepareAsync(CancellationToken.None);

    /// <summary>Opens <see cref="DiagnosticsPath" /> in the system file explorer.</summary>
    [RelayCommand]
    private void OpenDiagnosticsFolder()
    {
        if (DiagnosticsPath is { } path)
        {
            _shellLauncher.OpenFolder(path);
        }
    }

    /// <summary>Checks for a paused run from a previous app session (AC-W7) and, when found,
    /// populates <see cref="HasResumableSession" />/<see cref="ResumeSummary" /> instead of
    /// silently discarding it.</summary>
    public async Task<bool> CheckForResumableSessionAsync(CancellationToken cancellationToken = default)
    {
        var result = await _resumeWorkflowUseCase.ExecuteAsync(cancellationToken);
        HasResumableSession = result.IsSuccess;
        ResumeSummary = result.IsSuccess
            ? $"Resuming at {result.Value.Snapshot.State} (detected screen: {result.Value.DetectedScreen.Name})."
            : null;
        OnPropertyChanged(nameof(HasResumableSession));
        OnPropertyChanged(nameof(ResumeSummary));
        return HasResumableSession;
    }

    private void RaiseCanExecuteChangedFor(string? propertyName, string expected)
    {
        if (string.Equals(propertyName, expected, StringComparison.Ordinal))
        {
            PrepareCommand.NotifyCanExecuteChanged();
            UpdatePrepareBlockers();
        }
    }

    /// <summary>Handles the inner <see cref="PrepareShortWorkflow.Progress" /> event, which fires for
    /// every step of whichever platform is currently running — the single selected one, or (during a
    /// batch) the platform at <see cref="_currentSectionIndex" />. During a batch, the terminal
    /// Completed/Failed statuses are left to <see cref="OnBatchProgress" /> to interpret (a platform
    /// reaching <c>Completed</c> here does not mean the whole batch is done), so only the step rail
    /// itself, and the shared ACTION REQUIRED panel for an inner manual action, are updated here.</summary>
    internal void OnProgress(object? sender, WorkflowProgress e) =>
        _dispatcher.RunOnUi(() =>
        {
            switch (e.Status)
            {
                case WorkflowStatus.Paused:
                    SetRowStatus(e.StepLabelKey, StepStatus.ActionRequired);
                    ApplyManualAction(_workflow.PendingAction);
                    break;

                case WorkflowStatus.Failed:
                    SetRowStatus(e.StepLabelKey, StepStatus.Failed);
                    if (!IsBatch)
                    {
                        IsRunning = false;
                        // A locked phone never lands here: the engine pauses on UnlockDevice instead (the ACTION
                        // REQUIRED panel), and Continue retries the same step.
                        IsDraftPromptGuidance = _workflow.LastError?.Code == DraftPromptShownErrorCode;
                        IsFailed = !IsDraftPromptGuidance;
                        FailureMessage = _workflow.LastError?.Message;
                        DiagnosticsPath = _workflow.LastError?.DiagnosticsPath;
                    }

                    // During a batch, PrepareBatchWorkflow raises its own Progress right after this one
                    // resolves; OnBatchProgress shows the AwaitingUserDecision bar instead, so the plain
                    // failure panel above is reserved for a single-platform run.
                    break;

                case WorkflowStatus.Cancelled:
                    IsRunning = false;
                    IsActionRequired = false;
                    break;

                case WorkflowStatus.Completed:
                    MarkAllDone();
                    IsActionRequired = false;
                    if (!IsBatch)
                    {
                        IsRunning = false;
                        IsCompleted = true;
                        (CompletionTitle, CompletionMessage) = DescribeCompletion(e.State, _workflow.Warnings);
                        if (e.State == WorkflowState.ReleaseScheduled && _workflow.Warnings.Count > 0)
                        {
                            SetFinalRowLabel("Schedule not confirmed — check YouTube Studio");
                        }
                    }

                    break;

                case WorkflowStatus.Running:
                default:
                    IsActionRequired = false;
                    if (e.Message == "Skipped")
                    {
                        // docs/plan/11: the music step (and, right after it, the audio step when this run
                        // has one) was skipped rather than run. The row(s) go straight from Pending to
                        // Skipped here; the next step's own "Started" event (still Running, message
                        // "Started") advances the rail past them via AdvancePast the ordinary way.
                        ApplySkipped(e.StepLabelKey);
                    }
                    else
                    {
                        AdvancePast(e.StepLabelKey);
                    }

                    break;
            }

            PrepareCommand.NotifyCanExecuteChanged();
            UpdatePrepareBlockers();
            UpdateElapsed();
        });

    /// <summary>Handles <see cref="PrepareBatchWorkflow.Progress" />: shows the AwaitingUserPublish /
    /// AwaitingUserDecision bars, collapses a section once the batch has moved past it, and shows the
    /// batch summary once every platform has been processed (docs/plan/09 §5.1).</summary>
    private void OnBatchProgress(object? sender, BatchProgress e) => _dispatcher.RunOnUi(() => ApplyBatchProgress(e));

    private void ApplyBatchProgress(BatchProgress e)
    {
        switch (e.Message)
        {
            case "Started":
                _currentSectionIndex = e.Index;
                for (var i = 0; i < Sections.Count; i++)
                {
                    if (i < e.Index)
                    {
                        CollapseSectionWithResult(i);
                    }

                    Sections[i].IsCurrent = i == e.Index;
                }

                _runningPlatform = e.Platform;
                OnPropertyChanged(nameof(RunningPlatformName));
                IsAwaitingUserPublish = false;
                IsAwaitingUserDecision = false;
                break;

            case "ReadyForReview":
                IsAwaitingUserPublish = true;
                AwaitingUserPublishMessage = $"Ready for review on {PlatformDisplay.Name(e.Platform)}. Publish it on the phone, then press Continue.";
                IsAwaitingUserDecision = false;
                break;

            case "Failed":
                IsAwaitingUserDecision = true;
                AwaitingUserDecisionMessage = _batch.LastError?.Message;
                IsAwaitingUserPublish = false;
                break;

            case "DraftSaved":
            case "ReleaseScheduled":
            case "Skipped":
                IsAwaitingUserPublish = false;
                IsAwaitingUserDecision = false;
                break;

            case "Paused":
                IsAwaitingUserPublish = false;
                IsAwaitingUserDecision = false;
                break;

            case "Cancelled":
                for (var i = e.Index; i < Sections.Count; i++)
                {
                    CollapseSectionWithResult(i);
                }

                IsRunning = false;
                IsActionRequired = false;
                IsAwaitingUserPublish = false;
                IsAwaitingUserDecision = false;
                break;

            case "Completed":
                if (Sections.Count > 0)
                {
                    CollapseSectionWithResult(Sections.Count - 1);
                }

                IsRunning = false;
                IsActionRequired = false;
                IsAwaitingUserPublish = false;
                IsAwaitingUserDecision = false;
                IsCompleted = true;
                CompletionTitle = "Batch completed";
                CompletionMessage = BuildBatchSummary();
                break;
        }

        PrepareCommand.NotifyCanExecuteChanged();
        UpdatePrepareBlockers();
        UpdateElapsed();
    }

    /// <summary>Marks a section the batch has moved past: its steps become Done (or Failed, for a
    /// failed platform) and <see cref="PlatformSectionViewModel.OutcomeText" /> summarizes the
    /// platform's <see cref="BatchPlatformOutcome" />.</summary>
    private void CollapseSectionWithResult(int index)
    {
        if (index < 0 || index >= Sections.Count)
        {
            return;
        }

        var section = Sections[index];
        section.IsCurrent = false;
        section.IsCollapsed = true;

        var result = index < _batch.Results.Count ? _batch.Results[index] : new BatchPlatformResult(section.Platform, new BatchPlatformOutcome.NotStarted(), []);
        var outcome = result.Outcome;
        var isFailed = outcome is BatchPlatformOutcome.Failed;
        var baseOutcomeText = outcome switch
        {
            BatchPlatformOutcome.ReadyForReview => "Ready for review",
            BatchPlatformOutcome.DraftSaved => "Draft saved",
            BatchPlatformOutcome.Skipped => "Skipped",
            BatchPlatformOutcome.Failed failed => $"Failed: {failed.Error.Message}",
            BatchPlatformOutcome.ReleaseScheduled => DescribeScheduledOutcome(result.Warnings),
            _ => "Not started",
        };
        // docs/plan/11: a platform whose music step recovered by leaving the picker names it here
        // ("Ready for review Music not added on TikTok: ...") rather than only in the batch's own summary.
        section.OutcomeText = outcome is BatchPlatformOutcome.ReleaseScheduled ? baseOutcomeText : AppendWarnings(baseOutcomeText, result.Warnings);

        foreach (var step in section.Steps)
        {
            if (step.Status is StepStatus.Pending or StepStatus.Running or StepStatus.ActionRequired)
            {
                step.Status = isFailed ? StepStatus.Failed : StepStatus.Done;
            }
        }
    }

    /// <summary>"3 of 3 ready for review" (Finish = StopAtReview) or "3 drafts saved; open each app on
    /// the phone to publish." (Finish = SaveDraft), the completed batch's summary bar text.</summary>
    private string BuildBatchSummary()
    {
        var results = _batch.Results;
        var scheduled = results.Count(r => r.Outcome is BatchPlatformOutcome.ReleaseScheduled && r.Warnings.Count == 0);
        var unconfirmed = results.Count(r => r.Outcome is BatchPlatformOutcome.ReleaseScheduled && r.Warnings.Count > 0);
        string baseSummary;
        if (_platformSelection.Finish == RunFinish.SaveDraft)
        {
            var saved = results.Count(r => r.Outcome is BatchPlatformOutcome.DraftSaved);
            var noun = saved == 1 ? "draft" : "drafts";
            baseSummary = $"{saved} {noun} saved; open each app on the phone to publish.";
        }
        else
        {
            var ready = results.Count(r => r.Outcome is BatchPlatformOutcome.ReadyForReview);
            baseSummary = $"{ready} of {results.Count} ready for review";
        }

        if (scheduled > 0)
        {
            baseSummary = baseSummary.TrimEnd('.') + $". YouTube scheduled for {_runReleaseText}";
        }

        if (unconfirmed > 0)
        {
            baseSummary = baseSummary.TrimEnd('.') + $". YouTube schedule for {_runReleaseText} not confirmed, check YouTube Studio";
        }

        // docs/plan/11: every platform's warnings (e.g. a skipped music step), so the batch summary
        // still mentions "music not added" even once a section has scrolled out of view.
        return AppendWarnings(baseSummary, results.SelectMany(r => r.Warnings).ToList());
    }

    /// <summary>The step rail the current progress event applies to: the single-platform
    /// <see cref="Steps" />, or (during a batch) the current platform's section.</summary>
    private ObservableCollection<WorkflowStepInfo> CurrentTargetSteps =>
        IsBatch && _currentSectionIndex >= 0 && _currentSectionIndex < Sections.Count
            ? Sections[_currentSectionIndex].Steps
            : Steps;

    private void BuildInitialSteps()
    {
        if (_platformSelection.IsMultiSelect)
        {
            IsBatch = true;
            Steps.Clear();
            BuildSectionsPreview();
            return;
        }

        IsBatch = false;
        Sections.Clear();
        Steps.Clear();
        var capabilities = _platformSelection.SelectedCapabilities;
        var platformName = _platformSelection.SelectedPlatformName;
        var creatorName = PlatformDisplay.CreatorName(_platformSelection.SelectedPlatform);
        var hasMusic = _music.SelectedTrack is not null;
        foreach (var step in BuildStepList(capabilities, platformName, creatorName, hasMusic, _schedule.FinishFor(capabilities.Platform)))
        {
            Steps.Add(step);
        }
    }

    /// <summary>Rebuilds <see cref="Sections" /> — one per selected platform, each with its own step
    /// rail — for the preview shown before Prepare is pressed, and again (fresh) at the start of an
    /// actual batch run.</summary>
    private void BuildSectionsPreview()
    {
        Sections.Clear();
        var platforms = _platformSelection.SelectedPlatforms;
        var capabilitiesList = _platformSelection.SelectedCapabilitiesList;
        var hasMusic = _music.SelectedTrack is not null;
        for (var i = 0; i < platforms.Count; i++)
        {
            var platform = platforms[i];
            var capabilities = capabilitiesList[i];
            var platformName = PlatformDisplay.Name(platform);
            var creatorName = PlatformDisplay.CreatorName(platform);
            var section = new PlatformSectionViewModel(platform, platformName);
            foreach (var step in BuildStepList(capabilities, platformName, creatorName, hasMusic, _schedule.FinishFor(platform)))
            {
                section.Steps.Add(step);
            }

            Sections.Add(section);
        }
    }

    /// <summary>Builds one platform's step rail (docs/plan/09 §5.1): mirrors
    /// <see cref="PrepareShortWorkflow" />'s own internal step list plus the two UI-only milestones.
    /// Shared by the single-platform <see cref="Steps" /> and each batch
    /// <see cref="PlatformSectionViewModel.Steps" />.</summary>
    private List<WorkflowStepInfo> BuildStepList(PlatformCapabilities capabilities, string platformName, string creatorName, bool hasMusic, RunFinish finish)
    {
        var steps = new List<WorkflowStepInfo>();
        var deviceLabel = _device.SelectedDevice is { } device ? $"Connected to {device.Model}" : "Connected to device";
        steps.Add(new WorkflowStepInfo(KeyDeviceConnected, deviceLabel, _device.IsConnected ? StepStatus.Done : StepStatus.Pending));
        steps.Add(new WorkflowStepInfo(KeyVideoSelected, "Video selected", _video.IsValid ? StepStatus.Done : StepStatus.Pending));
        steps.Add(new WorkflowStepInfo(KeyTransfer, "Transferring video…"));
        steps.Add(new WorkflowStepInfo(KeyTransferDone, "Video transferred"));
        steps.Add(new WorkflowStepInfo(KeyOpenApp, $"Opening {platformName}…"));
        steps.Add(new WorkflowStepInfo(KeyOpenCreator, $"Opening {creatorName}…"));
        steps.Add(new WorkflowStepInfo(KeySelectVideoInPlatform, "Selecting video…"));

        // Mirrors PrepareShortWorkflow.BuildSteps: without a track there is no music to search and nothing to mix.
        if (hasMusic && capabilities.SupportsMusicSelection)
        {
            steps.Add(new WorkflowStepInfo(KeySelectMusic, "Searching for music…"));
            steps.Add(new WorkflowStepInfo(KeySelectMusicDone, "Music selected"));
        }

        if (hasMusic && capabilities.SupportsAudioMixing)
        {
            steps.Add(new WorkflowStepInfo(KeyConfigureAudio, "Configuring audio…"));
        }

        if (capabilities.SupportsDescription)
        {
            steps.Add(new WorkflowStepInfo(KeyEnterTitle, "Entering title…"));
            steps.Add(new WorkflowStepInfo(KeyEnterDescription, "Entering description…"));
        }
        else
        {
            steps.Add(new WorkflowStepInfo(KeyEnterCaption, "Entering caption…"));
        }

        // FR-13: a drafts-capable platform with Finish == SaveDraft gets its own step and the final
        // row is relabelled; StopAtReview (or a platform without SupportsDrafts) keeps the original text.
        if (finish == RunFinish.SaveDraft && capabilities.SupportsDrafts)
        {
            steps.Add(new WorkflowStepInfo(KeySaveDraft, "Saving draft…"));
            steps.Add(new WorkflowStepInfo(KeyReadyForReview, "Draft saved"));
        }
        else if (finish == RunFinish.ScheduleRelease && capabilities.SupportsScheduledRelease)
        {
            // FR-20: the run ends by scheduling the release; the final row names the time when it is known.
            steps.Add(new WorkflowStepInfo(KeyScheduleRelease, "Scheduling release…"));
            var when = _schedule.ReleaseText;
            steps.Add(new WorkflowStepInfo(KeyReadyForReview, when is null ? "Scheduled" : $"Scheduled for {when}"));
        }
        else
        {
            steps.Add(new WorkflowStepInfo(KeyReadyForReview, "Ready for review"));
        }

        return steps;
    }

    private void AdvancePast(string stepLabelKey)
    {
        var doneKeys = stepLabelKey switch
        {
            "Workflow.Step.Transfer" => new[] { KeyTransfer, KeyTransferDone },
            "Workflow.Step.OpenApp" => new[] { KeyOpenApp },
            "Workflow.Step.OpenCreator" => new[] { KeyOpenCreator },
            "Workflow.Step.SelectVideoInPlatform" => new[] { KeySelectVideoInPlatform },
            "Workflow.Step.SelectMusic" => new[] { KeySelectMusic, KeySelectMusicDone },
            "Workflow.Step.ConfigureAudio" => new[] { KeyConfigureAudio },
            "Workflow.Step.EnterMetadata" => new[] { KeyEnterTitle, KeyEnterDescription, KeyEnterCaption },
            "Workflow.Step.SaveDraft" => new[] { KeySaveDraft },
            "Workflow.Step.ScheduleRelease" => new[] { KeyScheduleRelease },
            _ => Array.Empty<string>(),
        };

        foreach (var key in doneKeys)
        {
            SetRowStatus(key, StepStatus.Done);
        }

        var next = CurrentTargetSteps.FirstOrDefault(s => s.Status == StepStatus.Pending);
        next?.Status = StepStatus.Running;
    }

    /// <summary>Marks a music (or audio) step's row(s) <see cref="StepStatus.Skipped" /> instead of
    /// <see cref="StepStatus.Done" /> (docs/plan/11): the same key groupings <see cref="AdvancePast" />
    /// uses for those two steps, so both the "Searching for music…" and "Music selected" rows flip
    /// together, and the lone "Configuring audio…" row flips on its own.</summary>
    private void ApplySkipped(string stepLabelKey)
    {
        var skippedKeys = stepLabelKey switch
        {
            "Workflow.Step.SelectMusic" => new[] { KeySelectMusic, KeySelectMusicDone },
            "Workflow.Step.ConfigureAudio" => new[] { KeyConfigureAudio },
            _ => Array.Empty<string>(),
        };

        foreach (var key in skippedKeys)
        {
            SetRowStatus(key, StepStatus.Skipped);
        }
    }

    /// <summary>Appends <paramref name="warnings" /> to <paramref name="baseMessage" /> (docs/plan/11), or
    /// returns it unchanged when there are none — the single-platform completion bar and the batch
    /// section/summary text (see <see cref="CollapseSectionWithResult" />, <see cref="BuildBatchSummary" />)
    /// all use this so a run (or platform) with nothing to warn about reads exactly as it did before.</summary>
    private static string AppendWarnings(string baseMessage, IReadOnlyList<string> warnings) =>
        warnings.Count == 0 ? baseMessage : $"{baseMessage} {string.Join(" ", warnings)}";

    private void SetRowStatus(string key, StepStatus status)
    {
        foreach (var step in CurrentTargetSteps.Where(s => s.Key == key))
        {
            step.Status = status;
        }
    }

    private void SetFinalRowLabel(string label)
    {
        foreach (var step in CurrentTargetSteps.Where(s => s.Key == KeyReadyForReview))
        {
            step.Label = label;
        }
    }

    private void MarkAllDone()
    {
        foreach (var step in CurrentTargetSteps)
        {
            // docs/plan/11: a music (or audio) step the engine skipped stays visibly Skipped rather than
            // being overwritten Done just because the run went on to complete successfully.
            if (step.Status != StepStatus.Skipped)
            {
                step.Status = StepStatus.Done;
            }
        }
    }
}
