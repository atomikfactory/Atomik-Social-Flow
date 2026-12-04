using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>What resuming a paused/interrupted run found: the loaded snapshot and the screen the
/// automation detected on the device right now.</summary>
public sealed record ResumeOutcome(WorkflowSnapshot Snapshot, PlatformScreen DetectedScreen);

/// <summary>Loads the last saved <see cref="WorkflowSnapshot" />, re-detects the current screen on
/// the device, and reports whether the run can be resumed from there (AC-W7).</summary>
public sealed class ResumeWorkflowUseCase(IWorkflowStateStore stateStore, IPlatformAutomationRegistry registry, IDeviceService deviceService)
{
    /// <summary>Attempts to resume the last saved run.</summary>
    public async Task<Result<ResumeOutcome>> ExecuteAsync(CancellationToken cancellationToken)
    {
        var snapshotResult = await stateStore.LoadLatestAsync(cancellationToken).ConfigureAwait(false);
        if (snapshotResult.IsFailure)
        {
            return snapshotResult.Error;
        }

        if (snapshotResult.Value is not { } snapshot)
        {
            return new Error("Workflow.NoSnapshot", "There is no saved workflow to resume.");
        }

        if (snapshot.Status != WorkflowStatus.Paused)
        {
            return new Error("Workflow.CannotResume", "The saved run is not paused.");
        }

        var automationResult = registry.Get(snapshot.Draft.Platform);
        if (automationResult.IsFailure)
        {
            return automationResult.Error;
        }

        var deviceResult = await deviceService.GetInfoAsync(snapshot.DeviceSerial, cancellationToken).ConfigureAwait(false);
        if (deviceResult.IsFailure)
        {
            return deviceResult.Error.Code.Contains("DeviceLost", StringComparison.OrdinalIgnoreCase)
                ? new Error("Device.Lost", deviceResult.Error.Message)
                : deviceResult.Error;
        }

        var session = new PlatformSession(snapshot.DeviceSerial, snapshot.Draft.Platform);
        var screenResult = await automationResult.Value.DetectCurrentScreenAsync(session, cancellationToken).ConfigureAwait(false);
        if (screenResult.IsFailure)
        {
            return screenResult.Error;
        }

        var expectedState = snapshot.PendingAction?.ResumeState ?? snapshot.State;
        if (screenResult.Value.CorrespondingState != expectedState)
        {
            return new Error(
                "Workflow.CannotResume",
                $"Current screen '{screenResult.Value.Name}' does not match the expected step '{expectedState}'.");
        }

        return new ResumeOutcome(snapshot, screenResult.Value);
    }
}
