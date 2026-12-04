using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Application;

/// <summary>Applies and verifies the audio mix (AudioConfiguration -&gt; MetadataEntry). Never logs
/// a mix as applied unless it was actually verified (FR-11): an <c>Unverified</c> outcome pauses
/// with a <see cref="ManualActionKind.SetAudioMix" /> action instead.</summary>
// CA1859: several private helpers below return the StepOutcome base type on purpose, for use
// interchangeably in switch expressions per IWorkflowStep's contract.
// CA1873: the logged values are cheap int/string members, not an expensive computation; plain
// ILogger calls are already accepted project-wide (see Directory.Build.props' CA1848 note).
#pragma warning disable CA1859, CA1873
internal sealed class AudioConfigurationStep(ILogger logger) : IWorkflowStep
{
    public string LabelKey => "Workflow.Step.ConfigureAudio";

    public IReadOnlyList<WorkflowTrigger> Triggers { get; } = [WorkflowTrigger.AudioConfigured];

    public async Task<StepOutcome> ExecuteAsync(WorkflowStepContext context, CancellationToken cancellationToken)
    {
        var mix = context.Draft.AudioMix;
        var result = await context.Automation.ConfigureAudioMixAsync(context.Session!, mix, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return Fail(result.Error);
        }

        return result.Value switch
        {
            AudioMixOutcome.Applied applied => LogVerifiedAndComplete(applied.VerifiedMix),
            AudioMixOutcome.Unverified unverified => new StepOutcome.ManualActionRequired(BuildManualAction(mix, unverified.Reason)),
            _ => Fail(new Error("Audio.Unsupported", "The platform reported audio mixing as unsupported.")),
        };
    }

    public async Task<StepOutcome> VerifyAsync(WorkflowStepContext context, ManualActionRequest pendingAction, CancellationToken cancellationToken)
    {
        var mix = context.Draft.AudioMix;
        var result = await context.Automation.VerifyAudioMixAsync(context.Session!, mix, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return Fail(result.Error);
        }

        return result.Value switch
        {
            AudioMixVerification.Verified verified => LogVerifiedAndComplete(verified.ObservedMix),
            AudioMixVerification.Unverifiable u => LogUnverifiableAndContinue(u.Reason),
            _ => new StepOutcome.StillPending(pendingAction),
        };
    }

    private StepOutcome LogVerifiedAndComplete(AudioMix verifiedMix)
    {
        logger.LogInformation(
            "Audio mix verified: original={OriginalVolume}%, music={AddedMusicVolume}%.",
            verifiedMix.OriginalVolume.Value, verifiedMix.AddedMusicVolume.Value);
        return new StepOutcome.Completed();
    }

    private StepOutcome LogUnverifiableAndContinue(string reason)
    {
        var message = $"Audio mix could not be verified ({reason}); continuing on user confirmation.";
        logger.LogWarning("{Message}", message);
        return new StepOutcome.CompletedWithWarning(message);
    }

    private static ManualActionRequest BuildManualAction(AudioMix mix, string reason) => new(
        ManualActionKind.SetAudioMix,
        "Set audio mix",
        $"Could not verify the audio mix ({reason}). Set Original audio: {mix.OriginalVolume.Value}%, " +
        $"Added music: {mix.AddedMusicVolume.Value}%, then continue.",
        $"{mix.OriginalVolume.Value}/{mix.AddedMusicVolume.Value}",
        WorkflowState.AudioConfiguration);

    private static StepOutcome Fail(Error error) =>
        new StepOutcome.Failed(
            error.Code.Contains("DeviceLost", StringComparison.OrdinalIgnoreCase)
                ? new WorkflowError("Device.Lost", error.Message, WorkflowState.AudioConfiguration, null)
                : new WorkflowError(error.Code, error.Message, WorkflowState.AudioConfiguration, null));
}
#pragma warning restore CA1859, CA1873
