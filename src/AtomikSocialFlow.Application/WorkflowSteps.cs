using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Base for steps that never pause: <see cref="IWorkflowStep.VerifyAsync" /> simply
/// re-runs <see cref="IWorkflowStep.ExecuteAsync" />.</summary>
internal abstract class WorkflowStepBase : IWorkflowStep
{
    public abstract string LabelKey { get; }

    public abstract IReadOnlyList<WorkflowTrigger> Triggers { get; }

    public abstract Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken);

    public virtual Task<StepOutcome> VerifyAsync(WorkflowStepContext context, ManualActionRequest pendingAction, CancellationToken cancellationToken) =>
        ExecuteAsync(context, cancellationToken);

    protected static StepOutcome MapFailure(Error error, WorkflowState step) =>
        new StepOutcome.Failed(
            error.Code.Contains("DeviceLost", StringComparison.OrdinalIgnoreCase)
                ? new WorkflowError("Device.Lost", error.Message, step, null)
                : new WorkflowError(error.Code, error.Message, step, null));
}

/// <summary>Pushes the video to the device (VideoSelected -&gt; VideoTransferred).</summary>
internal sealed class TransferVideoStep(TransferVideoUseCase transferVideo) : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.Transfer";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.TransferCompleted];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var result = await transferVideo.ExecuteAsync(context.Device, context.Draft.Video, context.TransferProgress, cancellationToken)
            .ConfigureAwait(false);
        if (result.IsFailure)
        {
            return MapFailure(result.Error, WorkflowState.VideoSelected);
        }

        context.DeviceVideo = result.Value;
        return new StepOutcome.Completed();
    }
}

/// <summary>Opens the platform app (VideoTransferred -&gt; PlatformAppOpened).</summary>
internal sealed class OpenAppStep : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.OpenApp";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.AppOpened];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var result = await context.Automation.OpenAppAsync(context.Device, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return MapFailure(result.Error, WorkflowState.VideoTransferred);
        }

        context.Session = result.Value;
        return new StepOutcome.Completed();
    }
}

/// <summary>Opens the platform's creator (PlatformAppOpened -&gt; CreatorOpened).</summary>
internal sealed class OpenCreatorStep : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.OpenCreator";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.CreatorOpened];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var result = await context.Automation.OpenCreatorAsync(context.Session!, context.DeviceVideo!, cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? MapFailure(result.Error, WorkflowState.PlatformAppOpened) : new StepOutcome.Completed();
    }
}

/// <summary>Picks the transferred video inside the creator (CreatorOpened -&gt; VideoSelectedInPlatform
/// -&gt; MusicSelection/AudioConfiguration/MetadataEntry). Applies two triggers: the pick itself, then
/// the capability-driven routing transition out of VideoSelectedInPlatform, which is not backed by a
/// separate device call.</summary>
internal sealed class SelectVideoInPlatformStep : WorkflowStepBase
{
    public override string LabelKey => "Workflow.Step.SelectVideoInPlatform";

    public override IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.VideoPicked, WorkflowTrigger.MusicStepEntered];

    public override async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var result = await context.Automation.SelectVideoAsync(context.Session!, context.DeviceVideo!, cancellationToken).ConfigureAwait(false);
        return result.IsFailure ? MapFailure(result.Error, WorkflowState.CreatorOpened) : new StepOutcome.Completed();
    }
}
