using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android;

/// <summary>
/// Single-use permission to tap one platform's <c>releaseControl</c> selector (docs/plan/12 §3, FR-20). There is no public
/// constructor: the only way to obtain one is <see cref="TryIssue" />, which succeeds only when the schedule the phone actually
/// shows (read back from its own screen, in the phone's time zone) is the schedule the user asked for, and the schedule is still
/// far enough in the future that the platform cannot publish immediately. <see cref="UiDriver.TapAuthorizedAsync" /> additionally
/// refuses an authorization that is older than <see cref="MaximumAge" />, was used before, or whose schedule has meanwhile come
/// within <see cref="ReleaseSchedule.MinimumLeadTime" />.
/// </summary>
public sealed class ReleaseAuthorization
{
    /// <summary>How long after being issued an authorization may still be used.</summary>
    public static readonly TimeSpan MaximumAge = TimeSpan.FromSeconds(60);

    private int _consumed;

    private readonly ReleaseSchedule _schedule;

    private ReleaseAuthorization(ReleaseSchedule schedule, DateTimeOffset issuedAt)
    {
        _schedule = schedule;
        IssuedAt = issuedAt;
    }

    /// <summary>The instant the verified schedule goes public. (Named so the Android assemblies expose no member that sounds
    /// like a publish action; see the publish-safety reflection test.)</summary>
    public DateTimeOffset ScheduledFor => _schedule.PublishAt;

    /// <summary>When this authorization was issued.</summary>
    public DateTimeOffset IssuedAt { get; }

    /// <summary>True once <see cref="UiDriver.TapAuthorizedAsync" /> has committed to sending its tap (whether or not the tap
    /// then succeeded). A consumed authorization can never tap again.</summary>
    public bool IsConsumed => Volatile.Read(ref _consumed) != 0;

    /// <summary>Issues an authorization when <paramref name="observedPhoneWallClock" /> (the date and time the phone's own screen
    /// shows, to the minute) read in <paramref name="phoneZone" /> is the same instant as <paramref name="schedule" /> and
    /// <paramref name="schedule" /> is still at least <see cref="ReleaseSchedule.MinimumLeadTime" /> after <paramref name="now" />.
    /// Refuses a wall-clock time that is ambiguous or does not exist in the zone (daylight-saving transitions), because a read-back
    /// of it cannot prove which instant the phone will use.</summary>
    public static Result<ReleaseAuthorization> TryIssue(
        ReleaseSchedule schedule, DateTime observedPhoneWallClock, TimeZoneInfo phoneZone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(phoneZone);

        var observed = new DateTime(
            observedPhoneWallClock.Ticks - (observedPhoneWallClock.Ticks % TimeSpan.TicksPerMinute), DateTimeKind.Unspecified);

        if (phoneZone.IsInvalidTime(observed))
        {
            return Refused($"The phone's time {observed:yyyy-MM-dd HH:mm} does not exist in time zone '{phoneZone.Id}'.");
        }

        if (phoneZone.IsAmbiguousTime(observed))
        {
            return Refused($"The phone's time {observed:yyyy-MM-dd HH:mm} occurs twice in time zone '{phoneZone.Id}'.");
        }

        var observedInstant = new DateTimeOffset(observed, phoneZone.GetUtcOffset(observed));
        if (observedInstant != schedule.PublishAt)
        {
            return Refused(
                $"The phone shows {observed:yyyy-MM-dd HH:mm} in '{phoneZone.Id}' ({observedInstant:u}) but the schedule is {schedule.PublishAt:u}.");
        }

        if (!schedule.IsStillValidAt(now))
        {
            return Refused("The schedule is no longer at least 15 minutes away.");
        }

        return new ReleaseAuthorization(schedule, now);
    }

    /// <summary>Throws <see cref="ForbiddenActionException" /> unless this authorization may still be used at <paramref name="now" />.
    /// Does not consume it.</summary>
    internal void EnsureUsable(DateTimeOffset now, string selectorName)
    {
        if (IsConsumed)
        {
            throw Refusal(selectorName, "the release authorization was already used");
        }

        var age = now - IssuedAt;
        if (age < TimeSpan.Zero || age >= MaximumAge)
        {
            throw Refusal(selectorName, $"the release authorization is {age.TotalSeconds:0} s old (limit {MaximumAge.TotalSeconds:0} s)");
        }

        if (!_schedule.IsStillValidAt(now))
        {
            throw Refusal(selectorName, "the scheduled release is less than 15 minutes away");
        }
    }

    /// <summary>Marks the authorization used; false when it already was (so concurrent callers cannot both tap).</summary>
    internal bool TryConsume() => Interlocked.Exchange(ref _consumed, 1) == 0;

    internal static ForbiddenActionException Refusal(string selectorName, string reason) =>
        new($"Refusing to tap '{selectorName}': {reason}.", selectorName, innerException: null);

    private static Result<ReleaseAuthorization> Refused(string message) =>
        new Error(AutomationErrorCodes.VerificationFailed, message);
}
