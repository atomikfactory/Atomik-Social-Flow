namespace AtomikSocialFlow.Domain.Tests;

public sealed class ReleaseScheduleTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 3, 20, 0, 0, TimeSpan.FromHours(-7));

    [Fact]
    public void Create_ExactlyMinimumLeadTime_IsValid()
    {
        var result = ReleaseSchedule.Create(_now + ReleaseSchedule.MinimumLeadTime, _now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.PublishAt.ShouldBe(_now + ReleaseSchedule.MinimumLeadTime);
    }

    [Fact]
    public void Create_OneMinuteShortOfMinimumLeadTime_FailsWithTooSoon()
    {
        var result = ReleaseSchedule.Create(_now + ReleaseSchedule.MinimumLeadTime - TimeSpan.FromMinutes(1), _now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("ReleaseSchedule.TooSoon");
    }

    [Fact]
    public void Create_InThePast_FailsWithTooSoon()
    {
        ReleaseSchedule.Create(_now.AddDays(-1), _now).Error.Code.ShouldBe("ReleaseSchedule.TooSoon");
    }

    [Fact]
    public void Create_TruncatesSecondsAndSubSecondsKeepingTheOffset()
    {
        var publishAt = new DateTimeOffset(2026, 12, 10, 21, 30, 59, 999, TimeSpan.FromHours(-7));

        var schedule = ReleaseSchedule.Create(publishAt, _now).Value;

        schedule.PublishAt.ShouldBe(new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.FromHours(-7)));
        schedule.PublishAt.Offset.ShouldBe(TimeSpan.FromHours(-7));
    }

    [Fact]
    public void Create_TruncationIsAppliedBeforeTheLeadTimeCheck()
    {
        // 20:15:30 truncates to 20:15:00 = exactly 15 min ahead -> valid; 20:14:59 truncates to 20:14 -> too soon.
        ReleaseSchedule.Create(_now.AddMinutes(15).AddSeconds(30), _now).IsSuccess.ShouldBeTrue();
        ReleaseSchedule.Create(_now.AddMinutes(14).AddSeconds(59), _now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Create_ComparesDifferentOffsetsAsInstants()
    {
        // 03:20 UTC on Dec 4 is 20:20 -07:00 on Dec 3: 20 minutes after _now.
        var utcPublishAt = new DateTimeOffset(2026, 12, 4, 3, 20, 0, TimeSpan.Zero);
        ReleaseSchedule.Create(utcPublishAt, _now).IsSuccess.ShouldBeTrue();

        // 03:10 UTC is only 10 minutes after _now, although its wall-clock number is far larger.
        var tooSoon = new DateTimeOffset(2026, 12, 4, 3, 10, 0, TimeSpan.Zero);
        ReleaseSchedule.Create(tooSoon, _now).Error.Code.ShouldBe("ReleaseSchedule.TooSoon");
    }

    [Fact]
    public void IsStillValidAt_IsTrueUpToTheLeadTimeBoundaryAndFalseAfter()
    {
        var schedule = ReleaseSchedule.Create(_now.AddHours(1), _now).Value;

        schedule.IsStillValidAt(_now).ShouldBeTrue();
        schedule.IsStillValidAt(schedule.PublishAt - ReleaseSchedule.MinimumLeadTime).ShouldBeTrue();
        schedule.IsStillValidAt(schedule.PublishAt - ReleaseSchedule.MinimumLeadTime + TimeSpan.FromSeconds(1)).ShouldBeFalse();
        schedule.IsStillValidAt(schedule.PublishAt.AddMinutes(1)).ShouldBeFalse();
    }

    [Fact]
    public void IsStillValidAt_ComparesInstantsAcrossOffsets()
    {
        var schedule = ReleaseSchedule.Create(_now.AddHours(1), _now).Value;
        var nowInUtc = (_now + TimeSpan.FromMinutes(46)).ToUniversalTime();

        schedule.IsStillValidAt(nowInUtc).ShouldBeFalse();
    }
}
