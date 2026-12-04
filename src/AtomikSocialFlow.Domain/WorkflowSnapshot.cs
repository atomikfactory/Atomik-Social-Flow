namespace AtomikSocialFlow.Domain;

/// <summary>A persisted point-in-time record of a workflow run, sufficient to resume it after a
/// pause or app restart.</summary>
public sealed record WorkflowSnapshot(
    Guid RunId,
    WorkflowState State,
    WorkflowStatus Status,
    ShortDraft Draft,
    string DeviceSerial,
    DeviceVideoReference? DeviceVideo,
    ManualActionRequest? PendingAction,
    DateTimeOffset UpdatedAt);
