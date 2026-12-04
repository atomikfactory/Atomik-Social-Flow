namespace AtomikSocialFlow.Domain;

/// <summary>How a "Prepare Short" run ends once the platform's review screen has been reached
/// (FR-13, user decision 2026-09-22). The default keeps the original contract: stop with the
/// platform's own Publish control visible and untouched. <see cref="SaveDraft" /> additionally taps
/// the platform's own Save-draft control so the user can publish later from the phone; it is not
/// publishing, and it is only honoured when <see cref="PlatformCapabilities.SupportsDrafts" /> is true.</summary>
public enum RunFinish
{
    /// <summary>Stop at the review screen (the user publishes, or saves a draft, by hand).</summary>
    StopAtReview = 0,

    /// <summary>After the review screen is confirmed, save the post as a draft on the platform.</summary>
    SaveDraft = 1,

    /// <summary>FR-20 (user decision 2026-12-03, docs/plan/12): after the review screen is confirmed, set the
    /// platform's own scheduled release to <see cref="ShortDraft.Release" />, verify it twice, then let the
    /// platform's final control submit the scheduled (not yet public) Short. Only honoured when
    /// <see cref="PlatformCapabilities.SupportsScheduledRelease" /> is true and a <see cref="ReleaseSchedule" /> is set.</summary>
    ScheduleRelease = 2,
}
