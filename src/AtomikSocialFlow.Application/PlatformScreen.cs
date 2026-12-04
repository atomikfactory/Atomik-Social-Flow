using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>A screen recognized by <see cref="IMobilePlatformAutomation.DetectCurrentScreenAsync" />,
/// used for resume and diagnostics. <see cref="CorrespondingState" /> is null when the screen does not
/// map to a specific <see cref="WorkflowState" /> (e.g. an unrecognized screen).</summary>
public sealed record PlatformScreen(string Name, double Confidence, WorkflowState? CorrespondingState);
