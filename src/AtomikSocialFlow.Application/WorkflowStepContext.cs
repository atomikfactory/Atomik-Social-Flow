using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Mutable state shared across a run's steps: the fixed request/device/automation, plus
/// facts steps fill in as they complete (the device video reference, the platform session).</summary>
internal sealed class WorkflowStepContext
{
    /// <summary>This run's id.</summary>
    public required Guid RunId { get; init; }

    /// <summary>The serial of the device this run is bound to.</summary>
    public required string DeviceSerial { get; init; }

    /// <summary>The connected device, as of the start of the run.</summary>
    public required DeviceInfo Device { get; init; }

    /// <summary>The draft being prepared.</summary>
    public required ShortDraft Draft { get; init; }

    /// <summary>The automation for <see cref="ShortDraft.Platform" />.</summary>
    public required IMobilePlatformAutomation Automation { get; init; }

    /// <summary>Progress reporter for the transfer step, if the caller supplied one.</summary>
    public IProgress<TransferProgress>? TransferProgress { get; init; }

    /// <summary>Where the video landed on the device, set once the transfer step completes.</summary>
    public DeviceVideoReference? DeviceVideo { get; set; }

    /// <summary>The open platform-app session, set once <c>OpenAppStep</c> completes.</summary>
    public PlatformSession? Session { get; set; }

    /// <summary>Set by <see cref="ScheduleReleaseStep" /> immediately before it calls the platform's scheduled-release
    /// operation, and never cleared for this run: from that moment the platform's final control may have been tapped,
    /// so no later attempt of the step (an unlock retry, a resume, a re-run after a failure) may call it again.</summary>
    public bool ReleaseAttempted { get; set; }
}
