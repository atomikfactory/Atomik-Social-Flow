using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Application;

/// <summary>The platform-independent "Prepare Short" step runner (FR-08). Runs the ordered steps
/// derived from <see cref="WorkflowStateMachine" /> and the target platform's capabilities, emits
/// a start and an outcome <see cref="Progress" /> event per step, persists a <see cref="WorkflowSnapshot" />
/// after each transition, and stops automatically at <see cref="WorkflowState.ReadyForReview" /> —
/// nothing in this class, or anything it calls through <see cref="IMobilePlatformAutomation" />,
/// ever presses Publish (FR-12).</summary>
public sealed class PrepareShortWorkflow
{
    /// <summary>The code every platform automation's <c>OpenAppAsync</c> returns when it finds the lock screen.</summary>
    private const string DeviceLockedErrorCode = "Automation.DeviceLocked";

    private readonly IDeviceService _deviceService;
    private readonly IPlatformAutomationRegistry _registry;
    private readonly IWorkflowStateStore _stateStore;
    private readonly IDiagnosticsCollector _diagnostics;
    private readonly ILogger<PrepareShortWorkflow> _logger;
    private readonly TransferVideoUseCase _transferVideo;
    private readonly IClock? _clock;
    private readonly IScreenRotationLock? _rotationLock;

    private IReadOnlyList<IWorkflowStep> _steps = [];
    private int _stepIndex;
    private WorkflowStepContext? _context;

    /// <summary>The platform's capabilities narrowed to what this run actually uses: a draft without a
    /// track turns music selection and audio mixing off for the run, so both the step list and the
    /// state machine's capability-gated transitions skip those states together (docs/plan/03 §2).</summary>
    private PlatformCapabilities? _runCapabilities;
    private CancellationTokenSource? _cts;

    /// <summary>While paused on <see cref="ManualActionKind.UnlockDevice" />: the manual action whose verification the
    /// lock interrupted, or null when it interrupted the step itself. Resuming retries exactly that.</summary>
    private ManualActionRequest? _interruptedAction;

    /// <summary>Non-fatal notices recorded during the current run (docs/plan/11): a music step that
    /// recovered by leaving the picker instead of failing the run, and any <see cref="StepOutcome.CompletedWithWarning" />
    /// message a step reported. Cleared at the start of every <see cref="RunAsync" />.</summary>
    private readonly List<string> _warnings = [];

    /// <summary>Creates the engine. <paramref name="transferVideo" /> is injected rather than
    /// constructed internally so callers can share one <see cref="IVideoTransferService" /> instance.
    /// <paramref name="clock" /> (FR-20) is what the scheduled-release step re-checks the release time against;
    /// the system time is used when none is supplied. <paramref name="rotationLock" /> keeps the phone in portrait
    /// while a run segment is active (released when the run ends or pauses); none means the phone's rotation is left alone.</summary>
    public PrepareShortWorkflow(
        IDeviceService deviceService,
        IPlatformAutomationRegistry registry,
        IWorkflowStateStore stateStore,
        IDiagnosticsCollector diagnostics,
        ILogger<PrepareShortWorkflow> logger,
        TransferVideoUseCase transferVideo,
        IClock? clock = null,
        IScreenRotationLock? rotationLock = null)
    {
        _clock = clock;
        _rotationLock = rotationLock;
        _deviceService = deviceService;
        _registry = registry;
        _stateStore = stateStore;
        _diagnostics = diagnostics;
        _logger = logger;
        _transferVideo = transferVideo;
    }

    /// <summary>Raised twice per step under normal execution: once with <c>Message == "Started"</c>
    /// (Status <see cref="WorkflowStatus.Running" />, State still the pre-step state) right before the
    /// step runs, via <see cref="RunAsync" />'s pump loop or <see cref="ResumeAsync" />'s re-verification,
    /// and once with its outcome (completed, paused, or failed).</summary>
    public event EventHandler<WorkflowProgress>? Progress;

    /// <summary>This run's id, assigned by <see cref="RunAsync" />.</summary>
    public Guid RunId { get; private set; }

    /// <summary>The last automated milestone reached.</summary>
    public WorkflowState State { get; private set; } = WorkflowState.Disconnected;

    /// <summary>The current run status.</summary>
    public WorkflowStatus Status { get; private set; } = WorkflowStatus.Idle;

    /// <summary>The action awaiting the user, when <see cref="Status" /> is <see cref="WorkflowStatus.Paused" />.</summary>
    public ManualActionRequest? PendingAction { get; private set; }

    /// <summary>The error that caused <see cref="WorkflowStatus.Failed" />, when <see cref="Status" /> is <see cref="WorkflowStatus.Failed" />.</summary>
    public WorkflowError? LastError { get; private set; }

    /// <summary>Non-fatal notices from the current (or last) run, in the order recorded: a skipped music
    /// step names the platform, the original error, and the track to add by hand (docs/plan/11); a step
    /// reporting <see cref="StepOutcome.CompletedWithWarning" /> contributes its own message. Empty on a
    /// clean run. Cleared at the start of every <see cref="RunAsync" />.</summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <summary>Runs a "Prepare Short" workflow from <see cref="WorkflowState.VideoSelected" />
    /// through transfer, platform navigation, music, audio, and metadata, stopping at
    /// <see cref="WorkflowState.ReadyForReview" /> or pausing for a manual action.</summary>
    public async Task<Result> RunAsync(PrepareShortRequest request, IProgress<TransferProgress>? transferProgress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        RunId = Guid.NewGuid();
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        var deviceResult = await _deviceService.GetInfoAsync(request.DeviceSerial, _cts.Token).ConfigureAwait(false);
        if (deviceResult.IsFailure)
        {
            Status = WorkflowStatus.Failed;
            LastError = new WorkflowError(deviceResult.Error.Code, deviceResult.Error.Message, WorkflowState.Disconnected, null);
            return Result.Failure(deviceResult.Error);
        }

        var automationResult = _registry.Get(request.Draft.Platform);
        if (automationResult.IsFailure)
        {
            Status = WorkflowStatus.Failed;
            LastError = new WorkflowError(automationResult.Error.Code, automationResult.Error.Message, WorkflowState.Disconnected, null);
            return Result.Failure(automationResult.Error);
        }

        _context = new WorkflowStepContext
        {
            RunId = RunId,
            DeviceSerial = request.DeviceSerial,
            Device = deviceResult.Value,
            Draft = request.Draft,
            Automation = automationResult.Value,
            TransferProgress = transferProgress,
        };
        _runCapabilities = ForRun(automationResult.Value.Capabilities, request.Draft);
        _steps = BuildSteps(_runCapabilities, request.Draft);
        _stepIndex = 0;
        _interruptedAction = null;
        PendingAction = null;
        LastError = null;
        _warnings.Clear();
        State = WorkflowState.VideoSelected;
        Status = WorkflowStatus.Running;

        await using var rotation = await AcquireRotationAsync(request.DeviceSerial).ConfigureAwait(false);
        return await PumpAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>Re-verifies the pending action and, once confirmed (or unverifiable-but-continuing),
    /// resumes running the remaining steps. After a <see cref="ManualActionKind.UnlockDevice" /> pause it
    /// retries what the lock interrupted instead: the same step, or the verification of the same manual
    /// action. Returns <c>Workflow.CannotResume</c> when there is nothing paused.</summary>
    public async Task<Result> ResumeAsync(CancellationToken cancellationToken)
    {
        if (Status != WorkflowStatus.Paused || _context is null || PendingAction is null)
        {
            return new Error("Workflow.CannotResume", "There is no paused action to resume.");
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Status = WorkflowStatus.Running;

        await using var rotation = await AcquireRotationAsync(_context.DeviceSerial).ConfigureAwait(false);
        if (Status != WorkflowStatus.Running)
        {
            // Cancelled while the lock was being acquired: no step may run.
            return Result.Success();
        }

        var step = _steps[_stepIndex];
        EmitProgress(step.LabelKey, "Started");
        var actionToVerify = PendingAction.Kind == ManualActionKind.UnlockDevice ? _interruptedAction : PendingAction;
        _interruptedAction = null;
        var outcome = await AttemptAsync(step, actionToVerify, _cts.Token).ConfigureAwait(false);
        await ApplyOutcomeAsync(step, outcome, _cts.Token).ConfigureAwait(false);

        if (Status != WorkflowStatus.Running)
        {
            return Status == WorkflowStatus.Failed ? Result.Failure(new Error(LastError!.Code, LastError.Message)) : Result.Success();
        }

        return await PumpAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>Holds the portrait lock for one active segment. Never throws; null when there is no lock or it misbehaved.</summary>
    private async Task<IAsyncDisposable?> AcquireRotationAsync(string deviceSerial)
    {
        if (_rotationLock is null)
        {
            return null;
        }

        try
        {
            return await _rotationLock.AcquireAsync(deviceSerial).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not lock the screen rotation; continuing without it");
            return null;
        }
    }

    /// <summary>Cancels the run. Any in-flight step observes the cancellation and the engine records
    /// <see cref="WorkflowStatus.Cancelled" />; the device is left untouched (FR-19).</summary>
    public async Task CancelAsync()
    {
        _cts?.Cancel();
        if (Status is WorkflowStatus.Running or WorkflowStatus.Paused)
        {
            Status = WorkflowStatus.Cancelled;
            EmitProgress("Workflow.Cancelled", null);
            await SaveSnapshotAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }

    // CA1859: returns IReadOnlyList<IWorkflowStep> on purpose — it is assigned to the _steps field
    // of that type, and callers never need list-mutation members.
#pragma warning disable CA1859
    /// <summary>A draft without a track keeps the video's original audio: there is nothing to search for
    /// and nothing to mix, so music selection and audio mixing are treated as unsupported for this run
    /// even on a platform that offers them. (UI run 2026-09-22: a run started with no track reached
    /// <see cref="MusicSelectionStep" />, which handed the null selection to the automation, and the
    /// resulting exception left the app "Running" for ever.)</summary>
    private static PlatformCapabilities ForRun(PlatformCapabilities capabilities, ShortDraft draft) =>
        draft.Music is null
            ? capabilities with { SupportsMusicSelection = false, SupportsAudioMixing = false }
            : capabilities;

    private IReadOnlyList<IWorkflowStep> BuildSteps(PlatformCapabilities capabilities, ShortDraft draft)
    {
        var steps = new List<IWorkflowStep>
        {
            new TransferVideoStep(_transferVideo),
            new OpenAppStep(),
            new OpenCreatorStep(),
            new SelectVideoInPlatformStep(),
        };

        if (capabilities.SupportsMusicSelection)
        {
            steps.Add(new MusicSelectionStep());
        }

        if (capabilities.SupportsAudioMixing)
        {
            steps.Add(new AudioConfigurationStep(_logger));
        }

        steps.Add(new MetadataEntryStep());

        // FR-13: only when the user asked for it and the platform offers drafts (ShortDraft.Create already
        // rejects the combination otherwise). Nothing else is ever added after the review screen.
        if (draft.Finish == RunFinish.SaveDraft && capabilities.SupportsDrafts)
        {
            steps.Add(new SaveDraftStep());
        }

        // FR-20 (docs/plan/12): the one step that may end in the platform's final control being tapped; only for a
        // run that asked for it on a platform that can read the schedule back (ShortDraft.Create already enforces both).
        if (draft.Finish == RunFinish.ScheduleRelease && capabilities.SupportsScheduledRelease)
        {
            steps.Add(new ScheduleReleaseStep(() => _clock?.UtcNow ?? DateTimeOffset.UtcNow));
        }

        return steps;
    }
#pragma warning restore CA1859

    private async Task<Result> PumpAsync(CancellationToken cancellationToken)
    {
        while (Status == WorkflowStatus.Running && _stepIndex < _steps.Count)
        {
            var step = _steps[_stepIndex];
            EmitProgress(step.LabelKey, "Started");
            StepOutcome outcome;
            try
            {
                outcome = await AttemptAsync(step, pendingAction: null, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Status = WorkflowStatus.Cancelled;
                EmitProgress(step.LabelKey, "Cancelled");
                await SaveSnapshotAsync(CancellationToken.None).ConfigureAwait(false);
                return Result.Success();
            }

            await ApplyOutcomeAsync(step, outcome, cancellationToken).ConfigureAwait(false);
        }

        if (Status == WorkflowStatus.Failed)
        {
            return Result.Failure(new Error(LastError!.Code, LastError.Message));
        }

        return Result.Success();
    }

    /// <summary>One attempt at <paramref name="step" />: <see cref="IWorkflowStep.ExecuteAsync" />, or
    /// <see cref="IWorkflowStep.VerifyAsync" /> of <paramref name="pendingAction" /> when resuming one. Nothing runs
    /// while the phone is locked, and a step that fails on a locked phone (it locked mid-step, e.g. on screen
    /// timeout) is not a failure either: both pause on <see cref="ManualActionKind.UnlockDevice" />, and resuming
    /// retries this same attempt, never the next step (field report 2026-09-23: a batch moved on to TikTok).</summary>
    private async Task<StepOutcome> AttemptAsync(IWorkflowStep step, ManualActionRequest? pendingAction, CancellationToken cancellationToken)
    {
        if (await IsDeviceLockedAsync(cancellationToken).ConfigureAwait(false))
        {
            return UnlockRequired(pendingAction);
        }

        StepOutcome outcome;
        try
        {
            outcome = pendingAction is null
                ? await step.ExecuteAsync(_context!, cancellationToken).ConfigureAwait(false)
                : await step.VerifyAsync(_context!, pendingAction, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Steps report problems as StepOutcome.Failed; one that throws instead must still end the
            // run as Failed (with diagnostics) rather than escape here, where an async command would
            // swallow it and leave the UI on "Running" with no way out (UI run 2026-09-22).
            outcome = new StepOutcome.Failed(new WorkflowError(
                "Workflow.StepCrashed",
                $"Step '{step.LabelKey}' threw {ex.GetType().Name}: {ex.Message}",
                State,
                null));
        }

        if (outcome is StepOutcome.Failed failed
            && (string.Equals(failed.Error.Code, DeviceLockedErrorCode, StringComparison.Ordinal)
                || await IsDeviceLockedAsync(cancellationToken).ConfigureAwait(false)))
        {
            return UnlockRequired(pendingAction);
        }

        return outcome;
    }

    /// <summary>True only when the phone is known to be locked; an unreadable lock state lets the step run and
    /// report its own error.</summary>
    private async Task<bool> IsDeviceLockedAsync(CancellationToken cancellationToken)
    {
        var locked = await _deviceService.IsLockedAsync(_context!.DeviceSerial, cancellationToken).ConfigureAwait(false);
        return locked.IsSuccess && locked.Value;
    }

    private StepOutcome.ManualActionRequired UnlockRequired(ManualActionRequest? interruptedAction)
    {
        _interruptedAction = interruptedAction;
        return new StepOutcome.ManualActionRequired(new ManualActionRequest(
            ManualActionKind.UnlockDevice,
            "Unlock your phone",
            $"The phone is locked (or asleep). Unlock it and keep it unlocked until the run finishes, then press "
                + $"\"I did it — continue\": {_context!.Draft.Platform} retries the step it was on. "
                + "The app never unlocks the phone itself.",
            null,
            State));
    }

    private async Task ApplyOutcomeAsync(IWorkflowStep step, StepOutcome outcome, CancellationToken cancellationToken)
    {
        switch (outcome)
        {
            case StepOutcome.Completed:
                await AdvanceAsync(step, cancellationToken).ConfigureAwait(false);
                break;

            case StepOutcome.CompletedWithWarning completedWithWarning:
                _warnings.Add(completedWithWarning.Message);
                await AdvanceAsync(step, cancellationToken).ConfigureAwait(false);
                break;

            case StepOutcome.ManualActionRequired manual:
                PendingAction = manual.Action;
                Status = WorkflowStatus.Paused;
                await SaveSnapshotAsync(cancellationToken).ConfigureAwait(false);
                EmitProgress(step.LabelKey, "ManualActionRequired");
                break;

            case StepOutcome.StillPending stillPending:
                PendingAction = stillPending.Action;
                Status = WorkflowStatus.Paused;
                EmitProgress(step.LabelKey, "StillPending");
                break;

            case StepOutcome.Failed failed:
                if (step is MusicSelectionStep && await TryContinueAfterMusicFailureAsync(step, failed.Error, cancellationToken).ConfigureAwait(false))
                {
                    break;
                }

                await FailAsync(step, failed.Error, cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    /// <summary>Handles a <see cref="StepOutcome.Failed" /> outcome from <see cref="MusicSelectionStep" />
    /// (docs/plan/11, user decision 2026-09-28: "if [music selection] failed, it should not stop the
    /// workflow"). By the time this runs, <see cref="AttemptAsync" /> has already ruled out turning the
    /// failure into an <see cref="ManualActionKind.UnlockDevice" /> pause (that outcome would have been
    /// <see cref="StepOutcome.ManualActionRequired" />, handled by a different <c>case</c> above) — this
    /// method never runs for a locked phone caught there. A lost device (D2) still fails exactly as
    /// before: this returns <c>false</c> so the caller's own <see cref="FailAsync" /> runs unchanged.
    /// Otherwise: captures one diagnostics bundle for the *original* error (whether this ends in a skip or
    /// a failure), re-checks the lock (the recovery below still taps the phone), and asks the automation to
    /// leave its music picker. <see cref="MusicPickerExit.BackInEditor" />/<see cref="MusicPickerExit.BackInEditorWithSound" />
    /// skip the music (and audio) step and continue to the caption step (D3/D4); <see cref="MusicPickerExit.Unsupported" />
    /// (YouTube's default, D5) or a failed <c>LeaveMusicPickerAsync</c> itself (e) fail the run with the
    /// *original* music error — same code, message, state, and the diagnostics path captured here, never a
    /// second bundle. Always returns <c>true</c> once it has captured diagnostics: from that point on this
    /// method alone decides the run's fate for this failure — including a platform bug: this runs inside
    /// <see cref="ApplyOutcomeAsync" />, outside <see cref="AttemptAsync" />'s own try/catch, so an
    /// exception thrown by <c>LeaveMusicPickerAsync</c> (or the device calls around it) would otherwise
    /// escape <see cref="PumpAsync" />/<see cref="ResumeAsync" /> uncaught — the exact class of bug that
    /// once left the UI on "Running" forever (UI run 2026-09-22). A cancellation reaching here (the user
    /// pressed Cancel while the recovery itself was mid-flight) ends the run <see cref="WorkflowStatus.Cancelled" />,
    /// exactly like <see cref="PumpAsync" />'s own cancellation handling; any other exception fails the run
    /// with the original music error, reusing the diagnostics bundle already captured — never a second one.</summary>
    private async Task<bool> TryContinueAfterMusicFailureAsync(IWorkflowStep step, WorkflowError error, CancellationToken cancellationToken)
    {
        if (IsDeviceLostError(error))
        {
            return false;
        }

        var diagnosticsResult = await _diagnostics.CaptureAsync(
            new DiagnosticsContext(RunId, State, _context?.DeviceSerial, error.Message), CancellationToken.None).ConfigureAwait(false);
        var diagnosticsPath = diagnosticsResult.IsSuccess ? diagnosticsResult.Value : null;

        try
        {
            // D2: lock still pauses instead of skipping; resuming retries the music step itself (ExecuteAsync),
            // never a VerifyAsync of some prior pending action, so the interrupted action is always null here.
            if (await IsDeviceLockedAsync(cancellationToken).ConfigureAwait(false))
            {
                _interruptedAction = null;
                PendingAction = UnlockRequired(null).Action;
                Status = WorkflowStatus.Paused;
                await SaveSnapshotAsync(cancellationToken).ConfigureAwait(false);
                EmitProgress(step.LabelKey, "ManualActionRequired");
                return true;
            }

            var exitResult = await _context!.Automation.LeaveMusicPickerAsync(_context.Session!, cancellationToken).ConfigureAwait(false);
            if (exitResult.IsFailure || exitResult.Value is MusicPickerExit.Unsupported)
            {
                await FinalizeFailureAsync(step, error, diagnosticsPath, cancellationToken).ConfigureAwait(false);
                return true;
            }

            await SkipMusicAsync(step, error, exitResult.Value, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            Status = WorkflowStatus.Cancelled;
            EmitProgress(step.LabelKey, "Cancelled");
            await SaveSnapshotAsync(CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch (Exception)
        {
            await FinalizeFailureAsync(step, error, diagnosticsPath, cancellationToken).ConfigureAwait(false);
            return true;
        }
    }

    private static bool IsDeviceLostError(WorkflowError error) =>
        string.Equals(error.Code, "Device.Lost", StringComparison.Ordinal)
            || error.Code.Contains("DeviceLost", StringComparison.OrdinalIgnoreCase);

    /// <summary>The recovery itself (docs/plan/11 D3/D4): records a warning, fires
    /// <see cref="WorkflowTrigger.MusicSkipped" /> (MusicSelection -&gt; MetadataEntry, skipping
    /// <see cref="AudioConfigurationStep" /> too — there is no added music to balance), saves the
    /// snapshot, and emits a "Skipped" progress event for the music step (and the audio step, when this
    /// run has one) so the UI shows them as skipped rather than done before the run continues with the
    /// caption step.</summary>
    private async Task SkipMusicAsync(IWorkflowStep step, WorkflowError error, MusicPickerExit exit, CancellationToken cancellationToken)
    {
        var warning = BuildMusicSkippedWarning(_context!, error, exit);
        _logger.LogWarning("{Message}", warning);
        _warnings.Add(warning);

        var next = WorkflowStateMachine.Next(State, WorkflowTrigger.MusicSkipped, _runCapabilities ?? _context!.Automation.Capabilities);
        if (next.IsFailure)
        {
            // Unreachable in practice: MusicSkipped is only ever fired here, from MusicSelection, which
            // WorkflowStateMachine always accepts. Fail safely rather than silently carry on with a stale
            // State if that ever stops being true.
            await FinalizeFailureAsync(
                step, new WorkflowError("Workflow.InvalidTransition", next.Error.Message, State, null), null, cancellationToken).ConfigureAwait(false);
            return;
        }

        var nextIndex = _stepIndex + 1;
        var audioStep = nextIndex < _steps.Count ? _steps[nextIndex] as AudioConfigurationStep : null;
        if (audioStep is not null)
        {
            nextIndex++;
        }

        State = next.Value;
        _stepIndex = nextIndex;
        PendingAction = null;
        await SaveSnapshotAsync(cancellationToken).ConfigureAwait(false);

        EmitProgress(step.LabelKey, "Skipped");
        if (audioStep is not null)
        {
            EmitProgress(audioStep.LabelKey, "Skipped");
        }
    }

    private static string BuildMusicSkippedWarning(WorkflowStepContext context, WorkflowError error, MusicPickerExit exit)
    {
        var platform = context.Draft.Platform;
        var track = context.Draft.Music!.Track.DisplayName;
        var message = $"Music not added on {platform}: {error.Message} Add \"{track}\" on the phone before publishing.";
        if (exit is MusicPickerExit.BackInEditorWithSound withSound)
        {
            message += $" {platform} kept the sound \"{withSound.SoundLabel}\" — replace or remove it before publishing.";
        }

        return message;
    }

    private async Task AdvanceAsync(IWorkflowStep step, CancellationToken cancellationToken)
    {
        var state = State;
        foreach (var trigger in step.Triggers)
        {
            var next = WorkflowStateMachine.Next(state, trigger, _runCapabilities ?? _context!.Automation.Capabilities);
            if (next.IsFailure)
            {
                await FailAsync(
                    step,
                    new WorkflowError("Workflow.InvalidTransition", next.Error.Message, state, null),
                    cancellationToken).ConfigureAwait(false);
                return;
            }

            state = next.Value;
        }

        State = state;
        _stepIndex++;
        PendingAction = null;
        await SaveSnapshotAsync(cancellationToken).ConfigureAwait(false);

        if (_stepIndex >= _steps.Count)
        {
            Status = WorkflowStatus.Completed;
        }

        EmitProgress(step.LabelKey, null);
    }

    private async Task FailAsync(IWorkflowStep step, WorkflowError error, CancellationToken cancellationToken)
    {
        var diagnosticsResult = await _diagnostics.CaptureAsync(
            new DiagnosticsContext(RunId, State, _context?.DeviceSerial, error.Message), CancellationToken.None).ConfigureAwait(false);
        var diagnosticsPath = diagnosticsResult.IsSuccess ? diagnosticsResult.Value : null;
        await FinalizeFailureAsync(step, error, diagnosticsPath, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The tail end of <see cref="FailAsync" />, split out so <see cref="TryContinueAfterMusicFailureAsync" />
    /// can reuse it with a diagnostics bundle it already captured (docs/plan/11 (e): "no second diagnostics
    /// bundle") instead of capturing a second one for the same original error.</summary>
    private async Task FinalizeFailureAsync(IWorkflowStep step, WorkflowError error, string? diagnosticsPath, CancellationToken cancellationToken)
    {
        LastError = error with { DiagnosticsPath = diagnosticsPath };
        Status = WorkflowStatus.Failed;
        await SaveSnapshotAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogError("Workflow failed at {State}: {Message}", State, error.Message);
        EmitProgress(step.LabelKey, "Failed: " + error.Message);
    }

    private async Task SaveSnapshotAsync(CancellationToken cancellationToken)
    {
        if (_context is null)
        {
            return;
        }

        var snapshot = new WorkflowSnapshot(
            RunId, State, Status, _context.Draft, _context.DeviceSerial, _context.DeviceVideo, PendingAction, DateTimeOffset.UtcNow);
        await _stateStore.SaveAsync(snapshot, cancellationToken).ConfigureAwait(false);
    }

    private void EmitProgress(string stepLabelKey, string? message) =>
        Progress?.Invoke(this, new WorkflowProgress(State, Status, stepLabelKey, message, DateTimeOffset.UtcNow));
}
