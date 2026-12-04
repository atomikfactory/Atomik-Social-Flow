namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

public sealed class ScheduleWallClockTests
{
    [Theory]
    [InlineData("Dec 10, 2026, 9:30\u202fp.m.", 2026, 12, 10, 21, 30, true)]
    [InlineData("Dec 4, 2026, 12:00\u202fa.m.", 2026, 12, 4, 0, 0, true)]
    [InlineData("Dec 4, 2026, 12:05 p.m.", 2026, 12, 4, 12, 5, true)]
    [InlineData("Dec 4, 2026, 12:05\u00a0PM", 2026, 12, 4, 12, 5, true)]
    [InlineData("Jan 31, 2027, 21:30", 2027, 1, 31, 21, 30, false)]
    [InlineData("Dec 4, 2026, 00:00", 2026, 12, 4, 0, 0, false)]
    [InlineData("Sep. 3, 2026, 7:05 a.m.", 2026, 9, 3, 7, 5, true)]
    [InlineData("September 3, 2026, 7:05 a.m.", 2026, 9, 3, 7, 5, true)]
    public void TryParseFieldText_RecognisedForms_ReadTheWallClock(
        string text, int year, int month, int day, int hour, int minute, bool twelveHour)
    {
        ScheduleWallClock.TryParseFieldText(text, out var wallClock, out var usesTwelveHourClock).ShouldBeTrue();

        wallClock.ShouldBe(new DateTime(year, month, day, hour, minute, 0));
        usesTwelveHourClock.ShouldBe(twelveHour);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Scheduled")]
    [InlineData("Dec 32, 2026, 9:30 p.m.")]
    [InlineData("Feb 30, 2026, 9:30 p.m.")]
    [InlineData("Dec 4, 2026, 13:30 p.m.")]
    [InlineData("Dec 4, 2026, 0:30 a.m.")]
    [InlineData("Dec 4, 2026, 24:00")]
    [InlineData("Dec 4, 2026, 9:60")]
    [InlineData("dez. 4, 2026, 9:30")]
    [InlineData("4 Dec 2026, 9:30")]
    public void TryParseFieldText_NotADateOrImpossible_IsRejected(string text)
    {
        ScheduleWallClock.TryParseFieldText(text, out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void TryParseFieldText_Null_IsRejected()
    {
        ScheduleWallClock.TryParseFieldText(null, out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void DayCellDescription_MatchesTheDatePickersCells()
    {
        ScheduleWallClock.DayCellDescription(new DateTime(2026, 12, 4)).ShouldBe("04 December 2026");
        ScheduleWallClock.DayCellDescription(new DateTime(2027, 1, 10)).ShouldBe("10 January 2027");
    }

    [Fact]
    public void TryParseDayCell_ReadsYearAndMonth()
    {
        ScheduleWallClock.TryParseDayCell("04 December 2026", out var year, out var month).ShouldBeTrue();
        year.ShouldBe(2026);
        month.ShouldBe(12);
        ScheduleWallClock.TryParseDayCell("Next month", out _, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("a.m.", "am")]
    [InlineData("P.M.", "pm")]
    [InlineData("PM", "pm")]
    [InlineData("p.m.\u202f", "pm")]
    [InlineData("noon", null)]
    [InlineData(null, null)]
    public void NormalizeMarker_ReducesToAmOrPm(string? label, string? expected)
    {
        ScheduleWallClock.NormalizeMarker(label).ShouldBe(expected);
    }

    [Theory]
    [InlineData(0, 12)]
    [InlineData(1, 1)]
    [InlineData(12, 12)]
    [InlineData(13, 1)]
    [InlineData(23, 11)]
    public void TwelveHour_ConvertsFromTwentyFourHour(int hour, int expected)
    {
        ScheduleWallClock.TwelveHour(hour).ShouldBe(expected);
    }
}
