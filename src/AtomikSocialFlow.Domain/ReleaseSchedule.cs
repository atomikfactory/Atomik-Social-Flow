namespace AtomikSocialFlow.Domain;

/// <summary>FR-20 (user decision 2026-12-03, docs/plan/12): when a YouTube Short should go public. The
/// instant is absolute (<see cref="PublishAt" /> carries the offset of the PC's local time zone the user
/// picked it in); the platform automation converts it to the phone's own time zone before typing it.
/// Constructed only via <see cref="Create" />, which refuses any instant less than
/// <see cref="MinimumLeadTime" /> in the future: a schedule that has already passed (or is about to)
/// could make the platform publish immediately, which this feature must never do.</summary>
public sealed record ReleaseSchedule
{
    /// <summary>The smallest gap between "now" and <see cref="PublishAt" /> that is accepted, both when the
    /// user picks the date and again right before the automation taps anything on the phone.</summary>
    public static readonly TimeSpan MinimumLeadTime = TimeSpan.FromMinutes(15);

    private ReleaseSchedule(DateTimeOffset publishAt)
    {
        PublishAt = publishAt;
    }

    /// <summary>The instant the Short goes public, truncated to the whole minute.</summary>
    public DateTimeOffset PublishAt { get; }

    /// <summary>Validates <paramref name="publishAt" /> against <paramref name="now" />: truncates seconds,
    /// then fails with <c>ReleaseSchedule.TooSoon</c> when it is less than <see cref="MinimumLeadTime" />
    /// after <paramref name="now" />.</summary>
    public static Result<ReleaseSchedule> Create(DateTimeOffset publishAt, DateTimeOffset now)
    {
        var local = publishAt.DateTime;
        var truncated = new DateTimeOffset(local.Ticks - (local.Ticks % TimeSpan.TicksPerMinute), publishAt.Offset);
        var schedule = new ReleaseSchedule(truncated);
        if (!schedule.IsStillValidAt(now))
        {
            return new Error(
                "ReleaseSchedule.TooSoon",
                "The release time must be at least 15 minutes from now, so the platform never publishes the Short immediately.");
        }

        return schedule;
    }

    /// <summary>True when this schedule is still at least <see cref="MinimumLeadTime" /> after <paramref name="now" />.</summary>
    public bool IsStillValidAt(DateTimeOffset now) => PublishAt >= now + MinimumLeadTime;
}
