using System.Collections.ObjectModel;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtomikSocialFlow.Presentation;

/// <summary>One platform's progress section in a multi-platform "Prepare" run
/// (docs/plan/09-tiktok-instagram.md §5.1/§5.2): its own copy of the step rail (built the same way as
/// the single-platform <see cref="WorkflowViewModel.Steps" />, via the same per-platform step list),
/// plus whether it is the platform currently running (<see cref="IsCurrent" />) or one the batch has
/// already moved past (<see cref="IsCollapsed" />, with <see cref="OutcomeText" /> summarizing what
/// happened). A platform not yet reached is neither current nor collapsed — its steps simply stay
/// pending. Exposed on the Prepare page with the <c>PlatformSection_&lt;Platform&gt;</c> automation
/// id (docs/plan/09 §5.1).</summary>
public sealed partial class PlatformSectionViewModel : ObservableObject
{
    /// <summary>Creates the section for <paramref name="platform" />, headed <paramref name="header" />
    /// ("YouTube", "Instagram", "TikTok").</summary>
    public PlatformSectionViewModel(Platform platform, string header)
    {
        Platform = platform;
        Header = header;
    }

    /// <summary>The platform this section tracks.</summary>
    public Platform Platform { get; }

    /// <summary>The section's display name.</summary>
    public string Header { get; }

    /// <summary>This platform's own step rail, built the same way as the single-platform run's
    /// <see cref="WorkflowViewModel.Steps" />.</summary>
    public ObservableCollection<WorkflowStepInfo> Steps { get; } = [];

    /// <summary>True while the batch is actively running (or paused on a manual action, or awaiting
    /// the user's publish/decision) for this platform.</summary>
    [ObservableProperty]
    private bool _isCurrent;

    /// <summary>True once the batch has moved past this platform (it finished, was skipped, or the
    /// batch never reached it because it was cancelled first); <see cref="OutcomeText" /> then
    /// summarizes what happened.</summary>
    [ObservableProperty]
    private bool _isCollapsed;

    /// <summary>A one-line outcome summary ("Ready for review", "Draft saved", "Skipped", "Failed: …"),
    /// set once <see cref="IsCollapsed" /> becomes true.</summary>
    [ObservableProperty]
    private string? _outcomeText;
}
