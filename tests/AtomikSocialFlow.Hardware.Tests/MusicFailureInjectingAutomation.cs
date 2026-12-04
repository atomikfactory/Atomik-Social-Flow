using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android;
using AtomikSocialFlow.Platforms.Android.TikTok;

namespace AtomikSocialFlow.Hardware.Tests;

/// <summary>
/// Test-only decorator (docs/plan/11-music-failure-continues.md) that makes the wrapped platform's
/// <see cref="IMobilePlatformAutomation.SelectMusicAsync" /> fail on every call, so
/// <see cref="PlatformRunHardwareTests" /> can exercise the engine's music-failure-skips-to-caption path
/// (<c>PrepareShortWorkflow.TryContinueAfterMusicFailureAsync</c>) against the real phone when
/// <c>ASF_HARDWARE_FAIL_MUSIC=1</c>. Every other member — including <see cref="LeaveMusicPickerAsync" />,
/// <see cref="Platform" /> and <see cref="Capabilities" /> — delegates straight to the real automation,
/// so the rest of the run (and the music-picker recovery itself) is exactly what production code does.
/// </summary>
internal sealed class MusicFailureInjectingAutomation : IMobilePlatformAutomation
{
    private static readonly TimeSpan _soundSheetTimeout = TimeSpan.FromSeconds(15);

    private readonly IMobilePlatformAutomation _inner;
    private readonly IUiDriverFactory? _tikTokUiDriverFactory;
    private readonly TikTokSelectorCatalog? _tikTokCatalog;

    /// <summary>Wraps <paramref name="inner" />. <paramref name="tikTokUiDriverFactory" /> and
    /// <paramref name="tikTokCatalog" /> are only needed — and only ever passed — when
    /// <paramref name="inner" /> automates TikTok, to reproduce the real 2026-09-28 failure path
    /// (opening the sound sheet) before failing; every other platform fails immediately without
    /// touching the device.</summary>
    public MusicFailureInjectingAutomation(
        IMobilePlatformAutomation inner,
        IUiDriverFactory? tikTokUiDriverFactory = null,
        TikTokSelectorCatalog? tikTokCatalog = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
        _tikTokUiDriverFactory = tikTokUiDriverFactory;
        _tikTokCatalog = tikTokCatalog;
    }

    /// <inheritdoc />
    public Platform Platform => _inner.Platform;

    /// <inheritdoc />
    public PlatformCapabilities Capabilities => _inner.Capabilities;

    /// <inheritdoc />
    public Task<Result<PlatformSession>> OpenAppAsync(DeviceInfo device, CancellationToken cancellationToken) =>
        _inner.OpenAppAsync(device, cancellationToken);

    /// <inheritdoc />
    public Task<Result> OpenCreatorAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken) =>
        _inner.OpenCreatorAsync(session, video, cancellationToken);

    /// <inheritdoc />
    public Task<Result> SelectVideoAsync(PlatformSession session, DeviceVideoReference video, CancellationToken cancellationToken) =>
        _inner.SelectVideoAsync(session, video, cancellationToken);

    /// <summary>Always fails (docs/plan/11 D1: only a *failed* music step continues). On TikTok, first
    /// reproduces what the real flow does before it can fail — tap the editor's sound button
    /// (<see cref="TikTokSelectors.EditorSoundButton" />) and wait for the sheet
    /// (<see cref="TikTokSelectors.Screens.SoundSheet" />) to show, which is where the real
    /// 2026-09-28 failure happened, with TikTok auto-applying a sound (docs/plan/11 M3) — so the
    /// engine's recovery (<c>LeaveMusicPickerAsync</c>) has the same sheet state a genuine failure
    /// would leave behind. Other platforms fail immediately, without touching the device.</summary>
    public async Task<Result<MusicSelectionOutcome>> SelectMusicAsync(
        PlatformSession session, MusicSelection selection, CancellationToken cancellationToken)
    {
        if (Platform == Platform.TikTok && _tikTokUiDriverFactory is not null && _tikTokCatalog is not null)
        {
            var ui = _tikTokUiDriverFactory.Create(session.DeviceSerial, _tikTokCatalog.Value);

            var tapSound = await ui.TapAsync(TikTokSelectors.EditorSoundButton, cancellationToken).ConfigureAwait(false);
            if (tapSound.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(tapSound.Error);
            }

            var waitSheet = await ui.WaitForScreenAsync(TikTokSelectors.Screens.SoundSheet, _soundSheetTimeout, cancellationToken)
                .ConfigureAwait(false);
            if (waitSheet.IsFailure)
            {
                return Result<MusicSelectionOutcome>.Failure(waitSheet.Error);
            }
        }

        return Result<MusicSelectionOutcome>.Failure(new Error(
            "HardwareTest.InjectedMusicFailure", "Injected by ASF_HARDWARE_FAIL_MUSIC to exercise the music-skip path."));
    }

    /// <inheritdoc />
    public Task<Result<MusicVerification>> VerifyMusicSelectedAsync(PlatformSession session, MusicSelection selection, CancellationToken cancellationToken) =>
        _inner.VerifyMusicSelectedAsync(session, selection, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MusicPickerExit>> LeaveMusicPickerAsync(PlatformSession session, CancellationToken cancellationToken) =>
        _inner.LeaveMusicPickerAsync(session, cancellationToken);

    /// <inheritdoc />
    public Task<Result<AudioMixOutcome>> ConfigureAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken) =>
        _inner.ConfigureAudioMixAsync(session, mix, cancellationToken);

    /// <inheritdoc />
    public Task<Result<AudioMixVerification>> VerifyAudioMixAsync(PlatformSession session, AudioMix mix, CancellationToken cancellationToken) =>
        _inner.VerifyAudioMixAsync(session, mix, cancellationToken);

    /// <inheritdoc />
    public Task<Result<MetadataOutcome>> EnterMetadataAsync(PlatformSession session, PublishMetadata metadata, CancellationToken cancellationToken) =>
        _inner.EnterMetadataAsync(session, metadata, cancellationToken);

    /// <inheritdoc />
    public Task<Result<ReviewReadiness>> NavigateToReviewAsync(PlatformSession session, CancellationToken cancellationToken) =>
        _inner.NavigateToReviewAsync(session, cancellationToken);

    /// <inheritdoc />
    public Task<Result<DraftOutcome>> SaveDraftAsync(PlatformSession session, CancellationToken cancellationToken) =>
        _inner.SaveDraftAsync(session, cancellationToken);

    /// <inheritdoc />
    public Task<Result<PlatformScreen>> DetectCurrentScreenAsync(PlatformSession session, CancellationToken cancellationToken) =>
        _inner.DetectCurrentScreenAsync(session, cancellationToken);
}
