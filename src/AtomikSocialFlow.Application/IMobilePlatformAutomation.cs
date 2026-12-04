using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Drives a single social platform's native Android app through the steps needed to
/// prepare a short, stopping once Publish is visible. Deliberately has no member whose name
/// resembles a publish/post/submit/upload action (FR-12, R9) — enforced by a reflection test in
/// AtomikSocialFlow.Application.Tests, and by the same rule applying to every implementation's
/// public surface.</summary>
public interface IMobilePlatformAutomation
{
    /// <summary>The platform this instance automates.</summary>
    Platform Platform { get; }

    /// <summary>What this platform supports; drives which workflow steps run.</summary>
    PlatformCapabilities Capabilities { get; }

    /// <summary>Opens the platform's app on <paramref name="device" />, returning a session used for
    /// the rest of the calls below.</summary>
    Task<Result<PlatformSession>> OpenAppAsync(DeviceInfo device, CancellationToken cancellationToken);

    /// <summary>Opens the platform's short/reel creator. May use <paramref name="video" /> for
    /// intent-based entry.</summary>
    Task<Result> OpenCreatorAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken);

    /// <summary>Picks the transferred video inside the creator.</summary>
    Task<Result> SelectVideoAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken);

    /// <summary>Searches for and selects <paramref name="selection" /> in the platform's native music picker.</summary>
    Task<Result<MusicSelectionOutcome>> SelectMusicAsync(PlatformSession session, MusicSelection selection, CancellationToken cancellationToken);

    /// <summary>Reads back the current music selection to confirm it matches <paramref name="selection" />.</summary>
    Task<Result<MusicVerification>> VerifyMusicSelectedAsync(PlatformSession session, MusicSelection selection, CancellationToken cancellationToken);

    /// <summary>Called by the engine only after music selection failed, never after a lock, a lost device or a
    /// cancel (user decision 2026-09-28, docs/plan/11): leaves whatever music/sound screen is showing and returns to
    /// the editor the caption step starts from, removing any sound the picker attached on its own, so the run goes on
    /// without music. Detects the screen before every Back and never presses Back on the editor itself (that leaves
    /// the creation flow). The default keeps the earlier behaviour for platforms that do not implement it (YouTube):
    /// <see cref="MusicPickerExit.Unsupported" />, and the run fails as before.</summary>
    Task<Result<MusicPickerExit>> LeaveMusicPickerAsync(PlatformSession session, CancellationToken cancellationToken) =>
        Task.FromResult(Result<MusicPickerExit>.Success(new MusicPickerExit.Unsupported()));

    /// <summary>Applies <paramref name="mix" /> through the platform's native volume controls.</summary>
    Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken);

    /// <summary>Reads back the current volume sliders to confirm they match <paramref name="mix" />.</summary>
    Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken);

    /// <summary>Enters <paramref name="metadata" /> and reads it back to confirm it matches.</summary>
    Task<Result<MetadataOutcome>> EnterMetadataAsync(PlatformSession session, PublishMetadata metadata, CancellationToken cancellationToken);

    /// <summary>Navigates to the final screen where Publish is visible, and stops. Never taps it.</summary>
    Task<Result<ReviewReadiness>> NavigateToReviewAsync(PlatformSession session, CancellationToken cancellationToken);

    /// <summary>FR-13 (user decision 2026-09-22): from the confirmed review screen, taps the platform's own
    /// Save-draft control and verifies the app left its creation flow. Never taps Publish/Post/Share/Upload;
    /// the draft control's selector must use exact id/text strategies and be fixture-tested against the publish
    /// control beside it. Must return <see cref="DraftOutcome.Unsupported" /> immediately when
    /// <see cref="Capabilities" />.<see cref="PlatformCapabilities.SupportsDrafts" /> is false.</summary>
    Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession session, CancellationToken cancellationToken);

    /// <summary>FR-20 (user decision 2026-12-03, docs/plan/12): from the confirmed review screen, sets the platform's
    /// own scheduled release to <paramref name="schedule" />, reads it back, re-opens the control and reads it back
    /// again, and only then taps the platform's final control so the Short is submitted as scheduled (non-public
    /// until <see cref="ReleaseSchedule.PublishAt" />). Any doubt before the final tap returns
    /// <see cref="ReleaseOutcome.Held" /> without tapping it. The engine calls this only for a run started
    /// with <see cref="RunFinish.ScheduleRelease" /> and only while the schedule is still at least
    /// <see cref="ReleaseSchedule.MinimumLeadTime" /> away. The default returns <see cref="ReleaseOutcome.Unsupported" />
    /// for platforms that do not implement it.</summary>
    Task<Result<ReleaseOutcome>> ScheduleReleaseAsync(PlatformSession session, ReleaseSchedule schedule, CancellationToken cancellationToken) =>
        Task.FromResult(Result<ReleaseOutcome>.Success(new ReleaseOutcome.Unsupported()));

    /// <summary>Identifies the screen currently showing, for resume and diagnostics.</summary>
    Task<Result<PlatformScreen>> DetectCurrentScreenAsync(PlatformSession session, CancellationToken cancellationToken);
}
