using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>A single progress notification raised by <c>PrepareShortWorkflow</c>, one per
/// step outcome. <paramref name="StepLabelKey" /> is a localization key (e.g. "Workflow.Step.Transfer")
/// the UI maps to platform-specific display text ("Opening YouTube...").</summary>
public sealed record WorkflowProgress(WorkflowState State, WorkflowStatus Status, string StepLabelKey, string? Message, DateTimeOffset Timestamp);
