using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>The result of <see cref="IMobilePlatformAutomation.SelectMusicAsync" />.</summary>
public abstract record MusicSelectionOutcome
{
    private MusicSelectionOutcome()
    {
    }

    /// <summary>A single candidate matched confidently and was selected.</summary>
    public sealed record Selected(string MatchedLabel, double Score) : MusicSelectionOutcome;

    /// <summary>No candidate matched the query.</summary>
    public sealed record NotFound(string Query, IReadOnlyList<string> Candidates) : MusicSelectionOutcome;

    /// <summary>Multiple candidates were plausible; none was confident enough to auto-select.</summary>
    public sealed record Ambiguous(IReadOnlyList<string> Candidates) : MusicSelectionOutcome;

    /// <summary>The platform does not support music selection.</summary>
    public sealed record Unsupported : MusicSelectionOutcome;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.LeaveMusicPickerAsync" /> (docs/plan/11).</summary>
public abstract record MusicPickerExit
{
    private MusicPickerExit()
    {
    }

    /// <summary>The app is back on its editor with no added sound: the video keeps its original audio.</summary>
    public sealed record BackInEditor : MusicPickerExit;

    /// <summary>The app is back on its editor, but a sound the automation could not remove is still attached (e.g.
    /// one TikTok applied by itself when its sound sheet opened). <paramref name="SoundLabel" /> is what the editor
    /// shows; the engine names it in the run's warning so the user changes it before publishing.</summary>
    public sealed record BackInEditorWithSound(string SoundLabel) : MusicPickerExit;

    /// <summary>The platform cannot leave its picker automatically; the run fails as it did before 2026-09-28.</summary>
    public sealed record Unsupported : MusicPickerExit;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.VerifyMusicSelectedAsync" />, used both
/// right after selection and when resuming from a manual-action pause.</summary>
public abstract record MusicVerification
{
    private MusicVerification()
    {
    }

    /// <summary>The picker shows the expected track selected.</summary>
    public sealed record Verified(string MatchedLabel) : MusicVerification;

    /// <summary>The picker shows a different track than expected.</summary>
    public sealed record Mismatch(string Reason) : MusicVerification;

    /// <summary>The selection could not be read back; the caller must rely on user confirmation.</summary>
    public sealed record Unverifiable(string Reason) : MusicVerification;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.ConfigureAudioMixAsync" />. Never report
/// <see cref="Applied" /> unless the mix was actually read back and matches.</summary>
public abstract record AudioMixOutcome
{
    private AudioMixOutcome()
    {
    }

    /// <summary>The mix was applied and verified by reading the sliders back.</summary>
    public sealed record Applied(AudioMix VerifiedMix) : AudioMixOutcome;

    /// <summary>The mix could not be verified after applying it.</summary>
    public sealed record Unverified(string Reason, AudioMix? Observed) : AudioMixOutcome;

    /// <summary>The platform does not support audio mixing.</summary>
    public sealed record Unsupported : AudioMixOutcome;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.VerifyAudioMixAsync" />, used when
/// resuming from a manual-action pause.</summary>
public abstract record AudioMixVerification
{
    private AudioMixVerification()
    {
    }

    /// <summary>The sliders read back match the expected mix.</summary>
    public sealed record Verified(AudioMix ObservedMix) : AudioMixVerification;

    /// <summary>The sliders read back do not match the expected mix.</summary>
    public sealed record Mismatch(string Reason, AudioMix? ObservedMix) : AudioMixVerification;

    /// <summary>The sliders could not be read.</summary>
    public sealed record Unverifiable(string Reason) : AudioMixVerification;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.EnterMetadataAsync" />.</summary>
public abstract record MetadataOutcome
{
    private MetadataOutcome()
    {
    }

    /// <summary>Title and description were entered and read back as expected. <c>VerifiedVisibility</c> (FR-14) is
    /// the visibility read back after the automation set the platform's most private option (e.g. YouTube
    /// "Private", Instagram "Close Friends"); null when the platform does not restrict visibility (e.g. TikTok,
    /// which defaults to "Everyone" — plan 11 D6), or when it could not be confirmed (the engine then pauses on
    /// platforms whose capabilities set <c>RestrictsVisibility</c>).</summary>
    public sealed record Entered(string VerifiedTitle, string VerifiedDescription, string? VerifiedVisibility = null) : MetadataOutcome;

    /// <summary>One or more fields could not be entered or verified.</summary>
    public sealed record PartiallyEntered(IReadOnlyList<string> Missing) : MetadataOutcome;
}

/// <summary>Result of <see cref="IMobilePlatformAutomation.SaveDraftAsync" /> (FR-13).</summary>
public abstract record DraftOutcome
{
    private DraftOutcome()
    {
    }

    /// <summary>The platform's Save-draft control was tapped and the app left its creation flow; <paramref name="ScreenAfter" /> names the screen it landed on.</summary>
    public sealed record Saved(string ScreenAfter) : DraftOutcome;

    /// <summary>The control was tapped (or could not be) but the expected screen did not follow; the user decides on the phone.</summary>
    public sealed record Unverified(string Reason) : DraftOutcome;

    /// <summary>The platform does not offer drafts (<see cref="PlatformCapabilities.SupportsDrafts" /> is false).</summary>
    public sealed record Unsupported : DraftOutcome;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.NavigateToReviewAsync" />. Reaching
/// <see cref="Ready" /> means the screen where Publish is visible is showing; it is never tapped.</summary>
public abstract record ReviewReadiness
{
    private ReviewReadiness()
    {
    }

    /// <summary>The final review screen is showing.</summary>
    public sealed record Ready(string ScreenName) : ReviewReadiness;

    /// <summary>The final review screen could not be reached.</summary>
    public sealed record NotReady(string Reason) : ReviewReadiness;
}

/// <summary>The result of <see cref="IMobilePlatformAutomation.ScheduleReleaseAsync" /> (FR-20, docs/plan/12).
/// The cases differ on the one fact that matters for safety: whether the platform's final control was tapped.</summary>
public abstract record ReleaseOutcome
{
    private ReleaseOutcome()
    {
    }

    /// <summary>The schedule was set, read back as <paramref name="ConfirmedText" /> (the platform's own wording,
    /// in the phone's time zone) twice, the final control was tapped and the app left its creation flow, landing
    /// on <paramref name="ScreenAfter" />.</summary>
    public sealed record Scheduled(string ConfirmedText, string ScreenAfter) : ReleaseOutcome;

    /// <summary>Held back: the schedule could not be set or verified, so the final control was NOT tapped. The phone is left
    /// where it stopped (visibility still Private from FR-14) for the user to finish by hand.</summary>
    public sealed record Held(string Reason) : ReleaseOutcome;

    /// <summary>Tapped but unconfirmed: the final control was tapped after a verified schedule, but leaving the creation flow could not be
    /// confirmed. The user checks the phone / YouTube Studio; nothing is ever re-tapped automatically.</summary>
    public sealed record TappedUnconfirmed(string Reason) : ReleaseOutcome;

    /// <summary>The platform does not offer scheduled release (<see cref="PlatformCapabilities.SupportsScheduledRelease" /> is false).</summary>
    public sealed record Unsupported : ReleaseOutcome;
}
