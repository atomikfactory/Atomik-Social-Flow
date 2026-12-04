using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Drives <see cref="PrepareShortWorkflow" /> sequentially over every platform selected for a
/// "prepare for several platforms in one push" run (docs/plan/09 §0 decision 4, §5.1, §5.2). The
/// phone can only show one platform's app at a time, so this type never starts a second platform's
/// run before the current one has reached a terminal or paused state; it takes its single
/// <see cref="PrepareShortWorkflow" /> by constructor injection and reuses that same instance,
/// unchanged, for every platform in the batch.
///
/// <para>Two known v1 simplifications: the video transfer happens once *per platform* — the inner
/// workflow's own transfer step does it, there is no shared single-transfer optimisation yet (see
/// docs/plan/09 §5.1) — and there is no persistence across app restarts (this type is in-memory
/// only; a batch interrupted by a crash or a locked phone cannot be resumed the way a single
/// <see cref="PrepareShortWorkflow" /> run can from its <see cref="WorkflowSnapshot" />).</para>
///
/// <para>Publish safety (FR-12): nothing here ever calls a member of <see cref="IMobilePlatformAutomation" />
/// directly — every device interaction happens inside the inner <see cref="PrepareShortWorkflow" />
/// run. The batch only ever moves forward because the user pressed Continue, Skip, or Retry after
/// publishing (or not) by hand on the phone; <see cref="BatchStatus.AwaitingUserPublish" /> names what
/// the *user* is doing, not an action this type performs (see <c>PublishSafetyTests</c>).</para></summary>
public sealed class PrepareBatchWorkflow
{
    private readonly PrepareShortWorkflow _inner;

    private IReadOnlyList<ShortDraft> _drafts = [];
    private BatchPlatformOutcome?[] _outcomes = [];
    private IReadOnlyList<string>[] _warnings = [];
    private string _deviceSerial = string.Empty;
    private IProgress<TransferProgress>? _transferProgress;
    private CancellationTokenSource? _cts;

    /// <summary>Creates the batch engine over <paramref name="inner" />, the single "Prepare Short"
    /// engine it drives one platform at a time.</summary>
    public PrepareBatchWorkflow(PrepareShortWorkflow inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <summary>Raised once with <c>Message == "Started"</c> right before a platform's run begins, and
    /// again with its outcome or, once every platform has been processed, "Completed". See
    /// <see cref="BatchProgress" />.</summary>
    public event EventHandler<BatchProgress>? Progress;

    /// <summary>The batch's own run status.</summary>
    public BatchStatus Status { get; private set; } = BatchStatus.Idle;

    /// <summary>The platform currently running, paused, or awaiting a decision. Null before the first
    /// platform starts and once the batch has completed.</summary>
    public Platform? CurrentPlatform { get; private set; }

    /// <summary>The 0-based index of <see cref="CurrentPlatform" /> in the request's draft order.</summary>
    public int CurrentIndex { get; private set; }

    /// <summary>The number of platforms in this batch.</summary>
    public int Count { get; private set; }

    /// <summary>The pending manual action from the current platform's inner <see cref="PrepareShortWorkflow" />
    /// run, when <see cref="Status" /> is <see cref="BatchStatus.Paused" />; otherwise null. A direct
    /// pass-through of the inner workflow's own <see cref="PrepareShortWorkflow.PendingAction" />.</summary>
    public ManualActionRequest? PendingAction => _inner.PendingAction;

    /// <summary>The error that failed the current platform's run, when <see cref="Status" /> is
    /// <see cref="BatchStatus.AwaitingUserDecision" />; otherwise null.</summary>
    public WorkflowError? LastError { get; private set; }

    /// <summary>The outcome of every platform so far: <see cref="BatchPlatformOutcome.NotStarted" />
    /// for one the batch has not reached yet. Valid at any point during or after a run, not only once
    /// <see cref="Status" /> is <see cref="BatchStatus.Completed" />.</summary>
    public IReadOnlyList<BatchPlatformResult> Results
    {
        get
        {
            var results = new List<BatchPlatformResult>(_drafts.Count);
            for (var i = 0; i < _drafts.Count; i++)
            {
                results.Add(new BatchPlatformResult(_drafts[i].Platform, _outcomes[i] ?? new BatchPlatformOutcome.NotStarted(), _warnings[i] ?? []));
            }

            return results;
        }
    }

    /// <summary>Starts the batch: runs each draft's platform in order through the inner
    /// <see cref="PrepareShortWorkflow" />, pausing as described on <see cref="BatchStatus" />.</summary>
    public async Task<Result> RunAsync(PrepareBatchRequest request, IProgress<TransferProgress>? transferProgress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Drafts.Count == 0)
        {
            return new Error("Batch.NoDrafts", "The batch must contain at least one draft.");
        }

        _deviceSerial = request.DeviceSerial;
        _drafts = request.Drafts;
        _transferProgress = transferProgress;
        _outcomes = new BatchPlatformOutcome?[_drafts.Count];
        _warnings = new IReadOnlyList<string>[_drafts.Count];
        Count = _drafts.Count;
        CurrentIndex = 0;
        LastError = null;

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return await RunLoopAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>Forwards to the inner run's <see cref="PrepareShortWorkflow.ResumeAsync" /> (valid only
    /// while <see cref="Status" /> is <see cref="BatchStatus.Paused" />), then continues the batch with
    /// that platform's result.</summary>
    public async Task<Result> ResumeAsync(CancellationToken cancellationToken)
    {
        if (Status != BatchStatus.Paused)
        {
            return new Error("Batch.CannotResume", "There is no paused action to resume.");
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await _inner.ResumeAsync(_cts.Token).ConfigureAwait(false);

        return HandleInnerOutcome()
            ? await RunLoopAsync(_cts.Token).ConfigureAwait(false)
            : Result.Success();
    }

    /// <summary>Moves on to the next platform after the current one reached
    /// <see cref="BatchStatus.AwaitingUserPublish" /> or <see cref="BatchStatus.AwaitingUserDecision" />.</summary>
    public async Task<Result> ContinueAsync(CancellationToken cancellationToken)
    {
        if (Status is not (BatchStatus.AwaitingUserPublish or BatchStatus.AwaitingUserDecision))
        {
            return new Error("Batch.CannotContinue", "There is no current platform to continue past.");
        }

        CurrentIndex++;
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return await RunLoopAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>Skips the current platform. While <see cref="BatchStatus.Paused" /> on an inner manual
    /// action, cancels that inner run first (<see cref="PrepareShortWorkflow.CancelAsync" />); while
    /// <see cref="BatchStatus.AwaitingUserPublish" />, the platform's review screen is left showing on
    /// the phone but the batch records <see cref="BatchPlatformOutcome.Skipped" /> instead of
    /// <see cref="BatchPlatformOutcome.ReadyForReview" />. Either way, the batch then moves on. Not
    /// offered while <see cref="BatchStatus.AwaitingUserDecision" /> (use <see cref="ContinueAsync" />
    /// or <see cref="RetryCurrentAsync" /> there).</summary>
    public async Task<Result> SkipCurrentAsync(CancellationToken cancellationToken)
    {
        if (Status == BatchStatus.Paused)
        {
            await _inner.CancelAsync().ConfigureAwait(false);
        }
        else if (Status != BatchStatus.AwaitingUserPublish)
        {
            return new Error("Batch.CannotSkip", "There is no current platform to skip.");
        }

        SetOutcome(CurrentIndex, new BatchPlatformOutcome.Skipped());
        EmitProgress(_drafts[CurrentIndex].Platform, CurrentIndex, "Skipped", BatchStatus.Running);
        CurrentIndex++;

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return await RunLoopAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>Re-runs the current platform's draft from scratch after
    /// <see cref="BatchStatus.AwaitingUserDecision" />.</summary>
    public async Task<Result> RetryCurrentAsync(CancellationToken cancellationToken)
    {
        if (Status != BatchStatus.AwaitingUserDecision)
        {
            return new Error("Batch.CannotRetry", "There is no failed platform to retry.");
        }

        _outcomes[CurrentIndex] = null;
        LastError = null;

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        return await RunLoopAsync(_cts.Token).ConfigureAwait(false);
    }

    /// <summary>Cancels the batch. An in-flight inner run is cancelled through
    /// <see cref="PrepareShortWorkflow.CancelAsync" />; the current platform keeps whatever outcome it
    /// already reached, or becomes <see cref="BatchPlatformOutcome.NotStarted" /> if it had not reached
    /// one yet, and every later platform is recorded <see cref="BatchPlatformOutcome.NotStarted" />.
    /// The device is left untouched, exactly as <see cref="PrepareShortWorkflow.CancelAsync" /> documents.</summary>
    public async Task CancelAsync()
    {
        _cts?.Cancel();

        if (Status is BatchStatus.Idle or BatchStatus.Completed or BatchStatus.Cancelled)
        {
            return;
        }

        if (_inner.Status is WorkflowStatus.Running or WorkflowStatus.Paused)
        {
            await _inner.CancelAsync().ConfigureAwait(false);
        }

        FillRemainingAsNotStarted(CurrentIndex);
        Status = BatchStatus.Cancelled;
        var platform = _drafts[Math.Min(CurrentIndex, _drafts.Count - 1)].Platform;
        EmitProgress(platform, CurrentIndex, "Cancelled", BatchStatus.Cancelled);
    }

    private async Task<Result> RunLoopAsync(CancellationToken cancellationToken)
    {
        Status = BatchStatus.Running;

        while (CurrentIndex < Count)
        {
            var draft = _drafts[CurrentIndex];
            CurrentPlatform = draft.Platform;
            EmitProgress(draft.Platform, CurrentIndex, "Started", BatchStatus.Running);

            await _inner.RunAsync(new PrepareShortRequest(_deviceSerial, draft), _transferProgress, cancellationToken).ConfigureAwait(false);

            if (!HandleInnerOutcome())
            {
                return Result.Success();
            }
        }

        CompleteBatch();
        return Result.Success();
    }

    /// <summary>Applies the inner workflow's current status/state to the current platform's outcome
    /// and the batch's own status. Returns true only when the batch should keep advancing on its own
    /// (the Finish = SaveDraft / ScheduleRelease paths, which never pause for the user once done).</summary>
    private bool HandleInnerOutcome()
    {
        var draft = _drafts[CurrentIndex];

        switch (_inner.Status)
        {
            case WorkflowStatus.Completed when _inner.State == WorkflowState.ReadyForReview:
                SetOutcome(CurrentIndex, new BatchPlatformOutcome.ReadyForReview());
                Status = BatchStatus.AwaitingUserPublish;
                EmitProgress(draft.Platform, CurrentIndex, "ReadyForReview", BatchStatus.AwaitingUserPublish);
                return false;

            case WorkflowStatus.Completed when _inner.State == WorkflowState.ReleaseScheduled:
                // Finish = ScheduleRelease (FR-20, docs/plan/12): the Short is scheduled on the platform, so there is
                // nothing for the user to publish by hand: no pause.
                SetOutcome(CurrentIndex, new BatchPlatformOutcome.ReleaseScheduled());
                EmitProgress(draft.Platform, CurrentIndex, "ReleaseScheduled", BatchStatus.Running);
                CurrentIndex++;
                return true;

            case WorkflowStatus.Completed:
                // The only other Completed state is DraftSaved (Finish = SaveDraft, docs/plan/09 §5.2): no pause.
                SetOutcome(CurrentIndex, new BatchPlatformOutcome.DraftSaved());
                EmitProgress(draft.Platform, CurrentIndex, "DraftSaved", BatchStatus.Running);
                CurrentIndex++;
                return true;

            case WorkflowStatus.Paused:
                Status = BatchStatus.Paused;
                EmitProgress(draft.Platform, CurrentIndex, "Paused", BatchStatus.Paused);
                return false;

            case WorkflowStatus.Failed:
                LastError = _inner.LastError;
                SetOutcome(CurrentIndex, new BatchPlatformOutcome.Failed(_inner.LastError!));
                Status = BatchStatus.AwaitingUserDecision;
                EmitProgress(draft.Platform, CurrentIndex, "Failed", BatchStatus.AwaitingUserDecision);
                return false;

            default:
                // WorkflowStatus.Cancelled: the caller-supplied token was cancelled directly (rather than
                // through this type's own CancelAsync) while the inner run was in flight. Idle/Running are
                // unreachable here: PrepareShortWorkflow.RunAsync/ResumeAsync never return with either.
                FillRemainingAsNotStarted(CurrentIndex);
                Status = BatchStatus.Cancelled;
                EmitProgress(draft.Platform, CurrentIndex, "Cancelled", BatchStatus.Cancelled);
                return false;
        }
    }

    private void CompleteBatch()
    {
        Status = BatchStatus.Completed;
        EmitProgress(_drafts[^1].Platform, Count, "Completed", BatchStatus.Completed);
        CurrentPlatform = null;
    }

    /// <summary>Records this platform's outcome, and (docs/plan/11) snapshots the inner run's own
    /// <see cref="PrepareShortWorkflow.Warnings" /> at this moment — e.g. a music step that recovered by
    /// leaving the picker — so they survive the next platform's run resetting them.</summary>
    private void SetOutcome(int index, BatchPlatformOutcome outcome)
    {
        _outcomes[index] = outcome;
        _warnings[index] = _inner.Warnings.Count > 0 ? _inner.Warnings.ToArray() : [];
    }

    private void FillRemainingAsNotStarted(int fromIndexInclusive)
    {
        for (var i = fromIndexInclusive; i < _outcomes.Length; i++)
        {
            _outcomes[i] ??= new BatchPlatformOutcome.NotStarted();
        }
    }

    private void EmitProgress(Platform platform, int index, string message, BatchStatus status) =>
        Progress?.Invoke(this, new BatchProgress(platform, index, Count, message, status));
}
