using CommunityToolkit.Mvvm.ComponentModel;

namespace AtomikSocialFlow.Presentation;

/// <summary>The visual state of one row in <see cref="WorkflowViewModel.Steps" />.</summary>
public enum StepStatus
{
    /// <summary>Not reached yet.</summary>
    Pending,

    /// <summary>Currently executing.</summary>
    Running,

    /// <summary>Completed successfully.</summary>
    Done,

    /// <summary>Failed; see the workflow's failure panel for details.</summary>
    Failed,

    /// <summary>Waiting on the ACTION REQUIRED panel.</summary>
    ActionRequired,

    /// <summary>Skipped rather than run (docs/plan/11, 2026-09-28): a music step that recovered from a
    /// failure by leaving the platform's picker instead of stopping the run, and (when this run has one)
    /// the audio step right after it — there is no added music to balance.</summary>
    Skipped,
}

/// <summary>One row of the "Prepare Short" progress list, e.g. "Transferring video..." while
/// running or "Video transferred" once done.</summary>
public sealed partial class WorkflowStepInfo : ObservableObject
{
    /// <summary>Creates a row keyed by <paramref name="key" /> (the workflow's internal step label
    /// key, or a UI-only key for milestones that are not backed by their own step).</summary>
    public WorkflowStepInfo(string key, string label, StepStatus status = StepStatus.Pending)
    {
        Key = key;
        _label = label;
        _status = status;
    }

    /// <summary>The step-label key this row tracks (matches <c>WorkflowProgress.StepLabelKey</c>
    /// for rows backed by a real step).</summary>
    public string Key { get; }

    [ObservableProperty]
    private string _label;

    [ObservableProperty]
    private StepStatus _status;
}
