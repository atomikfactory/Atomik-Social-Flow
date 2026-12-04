using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IMobilePlatformAutomation" /> with a full happy-path default (music
/// selected, audio applied and verified, metadata entered, review ready) that a test overrides one
/// field at a time. Records every call name in <see cref="CallLog" /> so AC-W2 can assert none of
/// them resembles a publish action. Has no publish/post/submit/upload member, by construction.</summary>
public sealed class FakePlatformAutomation : IMobilePlatformAutomation
{
    private static readonly VideoConstraints _defaultVideoConstraints = new(
        AllowedContainers: new[] { "mp4", "mov", "webm", "3gp" },
        MaxDuration: TimeSpan.FromSeconds(180),
        MaxFileSizeBytes: 2_000_000_000,
        MinShortSide: 240,
        PreferredAspectRatio: AspectRatio.FromDimensions(9, 16),
        RequireVertical: true);

    /// <inheritdoc />
    public Platform Platform { get; set; } = Platform.YouTube;

    /// <inheritdoc />
    public PlatformCapabilities Capabilities { get; set; } = new(
        Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: false,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: _defaultVideoConstraints);

    /// <summary>Every method name called so far, in call order.</summary>
    public List<string> CallLog { get; } = [];

    /// <summary>Invoked with the method name on every call, after it is logged and before it returns: lets a
    /// test change the world mid-step (e.g. the phone locking while music is being searched).</summary>
    public Action<string>? OnCall { get; set; }

    /// <summary>When set, <see cref="OpenAppAsync" /> fails with this error instead of succeeding.</summary>
    public Error? OpenAppFailure { get; set; }

    /// <summary>When set, <see cref="OpenCreatorAsync" /> fails with this error instead of succeeding.</summary>
    public Error? OpenCreatorFailure { get; set; }

    /// <summary>When set, <see cref="SelectVideoAsync" /> fails with this error instead of succeeding.</summary>
    public Error? SelectVideoFailure { get; set; }

    /// <summary>The outcome <see cref="SelectMusicAsync" /> returns on success.</summary>
    public MusicSelectionOutcome SelectMusicOutcome { get; set; } = new MusicSelectionOutcome.Selected("Artist - Title", 1.0);

    /// <summary>When set, <see cref="SelectMusicAsync" /> fails with this error instead of returning <see cref="SelectMusicOutcome" />.</summary>
    public Error? SelectMusicFailure { get; set; }

    /// <summary>When set, <see cref="SelectMusicAsync" /> throws it instead of returning (simulates a step that crashes).</summary>
    public Exception? SelectMusicException { get; set; }

    /// <summary>The outcome <see cref="VerifyMusicSelectedAsync" /> returns on success.</summary>
    public MusicVerification MusicVerification { get; set; } = new MusicVerification.Verified("Artist - Title");

    /// <summary>When set, <see cref="VerifyMusicSelectedAsync" /> fails with this error.</summary>
    public Error? VerifyMusicFailure { get; set; }

    /// <summary>The outcome <see cref="LeaveMusicPickerAsync" /> returns on success. Defaults to
    /// <see cref="MusicPickerExit.Unsupported" />, matching the interface's own default implementation
    /// (a platform that never overrides this member, e.g. YouTube) so a test that never touches this
    /// property sees exactly the pre-2026-09-28 behaviour: a failed music step fails the run.</summary>
    public MusicPickerExit LeaveMusicPickerExit { get; set; } = new MusicPickerExit.Unsupported();

    /// <summary>When set, <see cref="LeaveMusicPickerAsync" /> fails with this error instead of returning
    /// <see cref="LeaveMusicPickerExit" />.</summary>
    public Error? LeaveMusicPickerFailure { get; set; }

    /// <summary>When set, <see cref="LeaveMusicPickerAsync" /> throws it instead of returning — simulates
    /// a platform bug (an arbitrary exception) or a cancellation while the recovery is mid-flight
    /// (<see cref="OperationCanceledException" />), the follow-up hardening after docs/plan/11.</summary>
    public Exception? LeaveMusicPickerException { get; set; }

    /// <summary>The outcome <see cref="ConfigureAudioMixAsync" /> returns on success.</summary>
    public AudioMixOutcome ConfigureAudioMixOutcome { get; set; } = new AudioMixOutcome.Applied(AudioMix.Default);

    /// <summary>When set, <see cref="ConfigureAudioMixAsync" /> fails with this error.</summary>
    public Error? ConfigureAudioMixFailure { get; set; }

    /// <summary>The outcome <see cref="VerifyAudioMixAsync" /> returns on success.</summary>
    public AudioMixVerification AudioMixVerification { get; set; } = new AudioMixVerification.Verified(AudioMix.Default);

    /// <summary>When set, <see cref="VerifyAudioMixAsync" /> fails with this error.</summary>
    public Error? VerifyAudioMixFailure { get; set; }

    /// <summary>The outcome <see cref="EnterMetadataAsync" /> returns on success.</summary>
    public MetadataOutcome MetadataOutcome { get; set; } = new MetadataOutcome.Entered("Title", "Description");

    /// <summary>When set, <see cref="EnterMetadataAsync" /> fails with this error.</summary>
    public Error? EnterMetadataFailure { get; set; }

    /// <summary>The outcome <see cref="NavigateToReviewAsync" /> returns on success.</summary>
    public ReviewReadiness ReviewReadiness { get; set; } = new ReviewReadiness.Ready("FinalReviewWithPublish");

    /// <summary>When set, <see cref="NavigateToReviewAsync" /> fails with this error.</summary>
    public Error? NavigateToReviewFailure { get; set; }

    /// <summary>The outcome <see cref="SaveDraftAsync" /> returns on success (FR-13).</summary>
    public DraftOutcome DraftOutcome { get; set; } = new DraftOutcome.Saved("Home");

    /// <summary>When set, <see cref="SaveDraftAsync" /> fails with this error.</summary>
    public Error? SaveDraftFailure { get; set; }

    /// <summary>The outcome <see cref="ScheduleReleaseAsync" /> returns on success (FR-20, docs/plan/12).</summary>
    public ReleaseOutcome ReleaseOutcome { get; set; } = new ReleaseOutcome.Scheduled("Dec 10, 2026, 9:30 p.m.", "Home");

    /// <summary>When set, <see cref="ScheduleReleaseAsync" /> fails with this error.</summary>
    public Error? ScheduleReleaseFailure { get; set; }

    /// <summary>When set, <see cref="ScheduleReleaseAsync" /> throws it (after recording the call) instead of returning, e.g. an
    /// <see cref="OperationCanceledException" /> to simulate a cancel in the middle of the final tap.</summary>
    public Exception? ScheduleReleaseException { get; set; }

    /// <summary>Every schedule <see cref="ScheduleReleaseAsync" /> was called with, in call order.</summary>
    public List<ReleaseSchedule> ScheduledReleases { get; } = [];

    /// <summary>The screen <see cref="DetectCurrentScreenAsync" /> returns on success.</summary>
    public PlatformScreen DetectedScreen { get; set; } = new PlatformScreen("Home", 1.0, WorkflowState.PlatformAppOpened);

    /// <summary>When set, <see cref="DetectCurrentScreenAsync" /> fails with this error.</summary>
    public Error? DetectCurrentScreenFailure { get; set; }

    /// <inheritdoc />
    public Task<Result<PlatformSession>> OpenAppAsync(DeviceInfo device, CancellationToken cancellationToken)
    {
        Record(nameof(OpenAppAsync));
        return Task.FromResult(OpenAppFailure is { } error
            ? Result<PlatformSession>.Failure(error)
            : Result<PlatformSession>.Success(new PlatformSession(device.Serial, Platform)));
    }

    /// <inheritdoc />
    public Task<Result> OpenCreatorAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        Record(nameof(OpenCreatorAsync));
        return Task.FromResult(OpenCreatorFailure is { } error ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result> SelectVideoAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken)
    {
        Record(nameof(SelectVideoAsync));
        return Task.FromResult(SelectVideoFailure is { } error ? Result.Failure(error) : Result.Success());
    }

    /// <inheritdoc />
    public Task<Result<MusicSelectionOutcome>> SelectMusicAsync(PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        Record(nameof(SelectMusicAsync));
        if (SelectMusicException is { } exception)
        {
            throw exception;
        }

        return Task.FromResult(SelectMusicFailure is { } error
            ? Result<MusicSelectionOutcome>.Failure(error)
            : Result<MusicSelectionOutcome>.Success(SelectMusicOutcome));
    }

    /// <inheritdoc />
    public Task<Result<MusicVerification>> VerifyMusicSelectedAsync(PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        Record(nameof(VerifyMusicSelectedAsync));
        return Task.FromResult(VerifyMusicFailure is { } error
            ? Result<MusicVerification>.Failure(error)
            : Result<MusicVerification>.Success(MusicVerification));
    }

    /// <inheritdoc />
    public Task<Result<MusicPickerExit>> LeaveMusicPickerAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        Record(nameof(LeaveMusicPickerAsync));
        if (LeaveMusicPickerException is { } exception)
        {
            throw exception;
        }

        return Task.FromResult(LeaveMusicPickerFailure is { } error
            ? Result<MusicPickerExit>.Failure(error)
            : Result<MusicPickerExit>.Success(LeaveMusicPickerExit));
    }

    /// <inheritdoc />
    public Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        Record(nameof(ConfigureAudioMixAsync));
        return Task.FromResult(ConfigureAudioMixFailure is { } error
            ? Result<AudioMixOutcome>.Failure(error)
            : Result<AudioMixOutcome>.Success(ConfigureAudioMixOutcome));
    }

    /// <inheritdoc />
    public Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken)
    {
        Record(nameof(VerifyAudioMixAsync));
        return Task.FromResult(VerifyAudioMixFailure is { } error
            ? Result<AudioMixVerification>.Failure(error)
            : Result<AudioMixVerification>.Success(AudioMixVerification));
    }

    /// <inheritdoc />
    public Task<Result<MetadataOutcome>> EnterMetadataAsync(PlatformSession session, PublishMetadata metadata, CancellationToken cancellationToken)
    {
        Record(nameof(EnterMetadataAsync));
        return Task.FromResult(EnterMetadataFailure is { } error
            ? Result<MetadataOutcome>.Failure(error)
            : Result<MetadataOutcome>.Success(MetadataOutcome));
    }

    /// <inheritdoc />
    public Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        Record(nameof(SaveDraftAsync));
        if (!Capabilities.SupportsDrafts)
        {
            return Task.FromResult(Result<DraftOutcome>.Success(new DraftOutcome.Unsupported()));
        }

        return Task.FromResult(SaveDraftFailure is { } error
            ? Result<DraftOutcome>.Failure(error)
            : Result<DraftOutcome>.Success(DraftOutcome));
    }

    /// <inheritdoc />
    public Task<Result<ReleaseOutcome>> ScheduleReleaseAsync(PlatformSession session, ReleaseSchedule schedule, CancellationToken cancellationToken)
    {
        Record(nameof(ScheduleReleaseAsync));
        ScheduledReleases.Add(schedule);
        if (ScheduleReleaseException is { } exception)
        {
            throw exception;
        }

        if (!Capabilities.SupportsScheduledRelease)
        {
            return Task.FromResult(Result<ReleaseOutcome>.Success(new ReleaseOutcome.Unsupported()));
        }

        return Task.FromResult(ScheduleReleaseFailure is { } error
            ? Result<ReleaseOutcome>.Failure(error)
            : Result<ReleaseOutcome>.Success(ReleaseOutcome));
    }

    /// <inheritdoc />
    public Task<Result<ReviewReadiness>> NavigateToReviewAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        Record(nameof(NavigateToReviewAsync));
        return Task.FromResult(NavigateToReviewFailure is { } error
            ? Result<ReviewReadiness>.Failure(error)
            : Result<ReviewReadiness>.Success(ReviewReadiness));
    }

    /// <inheritdoc />
    public Task<Result<PlatformScreen>> DetectCurrentScreenAsync(PlatformSession session, CancellationToken cancellationToken)
    {
        Record(nameof(DetectCurrentScreenAsync));
        return Task.FromResult(DetectCurrentScreenFailure is { } error
            ? Result<PlatformScreen>.Failure(error)
            : Result<PlatformScreen>.Success(DetectedScreen));
    }

    private void Record(string methodName)
    {
        CallLog.Add(methodName);
        OnCall?.Invoke(methodName);
    }
}
