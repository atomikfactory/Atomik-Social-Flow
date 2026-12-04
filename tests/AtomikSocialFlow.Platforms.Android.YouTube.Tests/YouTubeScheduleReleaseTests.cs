using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

/// <summary>FR-20 (docs/plan/12 §3, AC-12.4/AC-12.5): <see cref="YouTubeAndroidAutomation.ScheduleReleaseAsync" /> against a scripted
/// phone built from the recorded 21.47.483 screens. The phone logs every tap, so "upload was never tapped" is asserted from the
/// call log rather than from the outcome alone.</summary>
public sealed class YouTubeScheduleReleaseTests
{
    private const string Serial = "ABCDEF01234567";
    private static readonly DateTimeOffset _start = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    private static YouTubeAndroidAutomation BuildAutomation(SchedulePhoneSimulator phone, FakeClock clock)
    {
        var catalog = new YouTubeSelectorCatalog(YouTubeSelectorCatalogLoader.Load().Value);
        return new YouTubeAndroidAutomation(
            new UiDriverFactory(phone, clock, NullLoggerFactory.Instance),
            catalog,
            new CreateButtonEntryStrategy(),
            new YouTubeMusicMatcher(),
            new YouTubeAudioMixer(),
            NullLogger<YouTubeAndroidAutomation>.Instance);
    }

    private static PlatformSession Session() => new(Serial, Platform.YouTube);

    /// <summary>The PC is in an arbitrary zone (+01:00 here): 2026-12-11 05:30 +01:00 is 21:30 on Dec 10 in Denver (-07:00).</summary>
    private static ReleaseSchedule PcSchedule(int year = 2026, int month = 12, int day = 11, int hour = 5, int minute = 30, double offsetHours = 1, DateTimeOffset? now = null) =>
        ReleaseSchedule.Create(new DateTimeOffset(year, month, day, hour, minute, 0, TimeSpan.FromHours(offsetHours)), now ?? _start).Value;

    private static async Task<(ReleaseOutcome Outcome, SchedulePhoneSimulator Phone)> RunAsync(
        ReleaseSchedule schedule, Action<SchedulePhoneSimulator>? configure = null, DateTimeOffset? clockStart = null)
    {
        var phone = new SchedulePhoneSimulator();
        configure?.Invoke(phone);
        var clock = new FakeClock(clockStart ?? _start);
        var result = await BuildAutomation(phone, clock).ScheduleReleaseAsync(Session(), schedule, CancellationToken.None);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        return (result.Value, phone);
    }

    [Fact]
    public void ShippedCatalog_OnlyTheUploadButtonIsAReleaseControl_AndItIsStillForbidden()
    {
        var catalog = YouTubeSelectorCatalogLoader.Load().Value;

        catalog.Selectors.Values.Where(s => s.ReleaseControl).Select(s => s.Name).ShouldBe([YouTubeSelectors.DetailsUploadButton]);
        catalog.GetSelector(YouTubeSelectors.DetailsUploadButton).Forbidden.ShouldBeTrue();
        catalog.GetSelector(YouTubeSelectors.DetailsSaveDraftButton).ReleaseControl.ShouldBeFalse();
    }

    [Fact]
    public async Task ShippedCatalog_PlainTapOnTheUploadButton_StillThrowsBeforeAnyAdbCall()
    {
        var phone = new SchedulePhoneSimulator();
        var catalog = YouTubeSelectorCatalogLoader.Load().Value;
        var ui = new UiDriver(phone, new FakeClock(_start), catalog, Serial, NullLogger<UiDriver>.Instance);

        await Should.ThrowAsync<ForbiddenActionException>(() => ui.TapAsync(YouTubeSelectors.DetailsUploadButton, CancellationToken.None));

        phone.Taps.ShouldBeEmpty();
        phone.DumpCount.ShouldBe(0);
    }

    [Fact]
    public void Capabilities_AdvertiseScheduledRelease()
    {
        YouTubeCapabilities.Value.SupportsScheduledRelease.ShouldBeTrue();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_HappyPath_ConvertsToThePhoneZoneTapsUploadExactlyOnceAndReportsScheduled()
    {
        var (outcome, phone) = await RunAsync(PcSchedule());

        var scheduled = outcome.ShouldBeOfType<ReleaseOutcome.Scheduled>();
        scheduled.ConfirmedText.ShouldContain("Dec 10, 2026, 9:30");
        scheduled.ConfirmedText.ShouldNotContain('\u202f');
        scheduled.ScreenAfter.ShouldBe(YouTubeSelectors.Screens.Home);
        phone.Displayed.ShouldBe(new DateTime(2026, 12, 10, 21, 30, 0));
        phone.UploadTaps.ShouldBe(1);
        phone.TapLog.Last().ShouldBe("Details:uploadButton");
        phone.ShellLog.ShouldContain("getprop persist.sys.timezone");
        phone.Dismissals.ShouldBe(0, "every tap was resolved from a fresh dump, none landed outside a moved dialog");
    }

    [Fact]
    public async Task ScheduleReleaseAsync_ReadsBackTwice_ReopeningThePickerBeforeTheFinalTap()
    {
        var (_, phone) = await RunAsync(PcSchedule());

        // details -> picker (first open, scheduled) ... Back -> details -> picker again (second read-back) -> Back -> upload.
        phone.TapLog.Count(t => t == "Details:visibilityRow").ShouldBe(2);
        var secondOpen = phone.TapLog.LastIndexOf("Details:visibilityRow");
        var upload = phone.TapLog.LastIndexOf("Details:uploadButton");
        secondOpen.ShouldBeLessThan(upload);
        phone.TapLog[(secondOpen + 1)..upload].ShouldBe(["PickerSchedule:back"]);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_TwentyFourHourPhone_TypesTheTwentyFourHourHourAndNeverTouchesAmPm()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.TwentyFourHour = true);

        var scheduled = outcome.ShouldBeOfType<ReleaseOutcome.Scheduled>();
        scheduled.ConfirmedText.ShouldBe("Dec 10, 2026, 21:30");
        phone.TypedText.ShouldBe(["21", "30"]);
        phone.TapLog.ShouldNotContain(t => t.Contains("amPm", StringComparison.Ordinal));
        phone.UploadTaps.ShouldBe(1);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_TwelveHourPhoneAlreadyOnTheRightMarker_DoesNotOpenTheDropdown()
    {
        // Phone zone UTC-7: 2026-12-10 09:30 a.m.; the phone's default marker is already a.m.
        var (outcome, phone) = await RunAsync(PcSchedule(day: 10, hour: 16, minute: 30, offsetHours: 0));

        var scheduled = outcome.ShouldBeOfType<ReleaseOutcome.Scheduled>();
        scheduled.ConfirmedText.ShouldContain("9:30");
        scheduled.ConfirmedText.ShouldContain("a.m.");
        phone.TapLog.ShouldNotContain(t => t.Contains("amPmSpinner", StringComparison.Ordinal));
        phone.UploadTaps.ShouldBe(1);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_PmTime_PicksPmFromTheDropdown()
    {
        var (_, phone) = await RunAsync(PcSchedule());

        phone.TapLog.ShouldContain("TimeText:amPmSpinner");
        phone.TapLog.ShouldContain("AmPmDropdown:option:p.m.");
    }

    [Theory]
    [InlineData(2026, 12, 20, 10, 15, "Dec 20, 2026, 3:15")] // same month, later day: no navigation
    [InlineData(2027, 2, 14, 15, 0, "Feb 14, 2027, 8:00")] // two months ahead, across the year boundary
    public async Task ScheduleReleaseAsync_TargetInAnotherMonth_NavigatesTheCalendar(int year, int month, int day, int hour, int minute, string expected)
    {
        var (outcome, phone) = await RunAsync(PcSchedule(year, month, day, hour, minute, offsetHours: 0));

        outcome.ShouldBeOfType<ReleaseOutcome.Scheduled>().ConfirmedText.ShouldContain(expected);
        phone.TapLog.Count(t => t == "DatePicker:nextMonth").ShouldBe(((year - 2026) * 12) + month - 12);
        phone.UploadTaps.ShouldBe(1);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_FirstReadBackMismatches_HoldsAndNeverTapsUpload()
    {
        // OK on the time dialog silently keeps the old value (12:00 a.m.): the first read-back disagrees.
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.IgnoreTimeCommit = true);

        outcome.ShouldBeOfType<ReleaseOutcome.Held>().Reason.ShouldContain("12:00");
        phone.UploadTaps.ShouldBe(0);
        phone.TapLog.Count(t => t == "Details:visibilityRow").ShouldBe(1, "no second look is needed once the first read-back already disagrees");
    }

    [Fact]
    public async Task ScheduleReleaseAsync_SecondReadBackMismatches_HoldsAndNeverTapsUpload()
    {
        // The first read-back is right, but after leaving and re-opening the picker the phone shows a different minute.
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.DriftOnReopen = TimeSpan.FromMinutes(1));

        outcome.ShouldBeOfType<ReleaseOutcome.Held>().Reason.ShouldContain("9:31");
        phone.UploadTaps.ShouldBe(0);
        phone.Published.ShouldBeFalse();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_PickerReopensCollapsed_HoldsEvenThoughExpandingItWouldShowTheRightDate()
    {
        // The second look must be a pure read: a collapsed picker is not allowed to be expanded into a "matching" value.
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.ReopenShowsCollapsedPicker = true);

        outcome.ShouldBeOfType<ReleaseOutcome.Held>();
        phone.UploadTaps.ShouldBe(0);
        phone.TapLog.Count(t => t == "Picker:scheduleRow").ShouldBe(1, "only the first pass may expand Schedule");
    }

    [Fact]
    public async Task ScheduleReleaseAsync_DateFieldCannotBeParsed_HoldsWithoutTappingUpload()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.DateFieldTextOverride = "4 dez. 2026 21:30");

        outcome.ShouldBeOfType<ReleaseOutcome.Held>();
        phone.UploadTaps.ShouldBe(0);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_UnknownPhoneTimeZone_HoldsBeforeTouchingTheScreen()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.TimeZoneId = "Mars/Olympus_Mons");

        outcome.ShouldBeOfType<ReleaseOutcome.Held>().Reason.ShouldContain("time zone");
        phone.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_TimeZoneCannotBeRead_HoldsBeforeTouchingTheScreen()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.TimeZoneId = null);

        outcome.ShouldBeOfType<ReleaseOutcome.Held>();
        phone.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_LocalTimeIsAmbiguousInThePhoneZone_HoldsBeforeTouchingTheScreen()
    {
        // 2027-11-07 01:30 occurs twice in Denver (07:30 UTC is the first one).
        var now = new DateTimeOffset(2027, 11, 6, 12, 0, 0, TimeSpan.Zero);
        var schedule = ReleaseSchedule.Create(new DateTimeOffset(2027, 11, 7, 7, 30, 0, TimeSpan.Zero), now).Value;

        var (outcome, phone) = await RunAsync(schedule, clockStart: now);

        outcome.ShouldBeOfType<ReleaseOutcome.Held>().Reason.ShouldContain("twice");
        phone.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_LeadTimeNoLongerHoldsAtCallTime_HoldsBeforeTouchingTheScreen()
    {
        var schedule = PcSchedule();
        var late = schedule.PublishAt.AddMinutes(-10);

        var (outcome, phone) = await RunAsync(schedule, clockStart: late);

        outcome.ShouldBeOfType<ReleaseOutcome.Held>();
        phone.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_NotOnTheReviewScreen_HoldsBeforeTouchingTheScreen()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.StartOnPicker());

        outcome.ShouldBeOfType<ReleaseOutcome.Held>().Reason.ShouldContain(YouTubeSelectors.Screens.UploadDetailsReadyForReview);
        phone.Taps.ShouldBeEmpty();
    }

    [Fact]
    public async Task ScheduleReleaseAsync_PhoneStaysOnTheDetailsScreenAfterTheTap_ReportsTappedUnconfirmedAndNeverRetaps()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.UploadLeavesDetailsScreen = false);

        outcome.ShouldBeOfType<ReleaseOutcome.TappedUnconfirmed>();
        phone.UploadTaps.ShouldBe(1);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_TheTapCallThrows_ReportsTappedUnconfirmedAndNeverRetaps()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.UploadTapThrows = true);

        outcome.ShouldBeOfType<ReleaseOutcome.TappedUnconfirmed>();
        phone.UploadTaps.ShouldBe(1);
    }

    [Fact]
    public async Task ScheduleReleaseAsync_TheTapCallReportsAFailure_ReportsTappedUnconfirmedAndNeverRetaps()
    {
        var (outcome, phone) = await RunAsync(PcSchedule(), p => p.UploadTapReportsFailure = true);

        outcome.ShouldBeOfType<ReleaseOutcome.TappedUnconfirmed>();
        phone.UploadTaps.ShouldBe(1);
    }
}
