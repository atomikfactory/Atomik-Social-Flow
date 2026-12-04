using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Platforms.Android.Selectors;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Platforms.Android.Tests;

/// <summary>docs/plan/12 §3: the three layers (selector flag, <see cref="ReleaseAuthorization" /> token, the driver's one
/// authorised tap) that together allow exactly one guarded tap on a forbidden control.</summary>
public sealed class ReleaseAuthorizationTests
{
    private const string Serial = "ABCDEF01234567";
    private static readonly DateTimeOffset _now = new(2026, 12, 3, 20, 0, 0, TimeSpan.Zero);

    private static readonly TimeZoneInfo _denver = TimeZoneInfo.FindSystemTimeZoneById("America/Denver");

    private const string CatalogJson = """
        {
          "schemaVersion": 1, "app": "test",
          "selectors": {
            "details.uploadButton": { "forbidden": true, "releaseControl": true, "strategies": [{ "resourceId": "upload_bottom_button" }] },
            "details.otherForbidden": { "forbidden": true, "strategies": [{ "resourceId": "other_forbidden" }] },
            "details.plain": { "strategies": [{ "resourceId": "plain" }] }
          },
          "screens": {}
        }
        """;

    private static UiHierarchy Hierarchy(params UiNode[] children)
    {
        var root = new UiNode(0, "hierarchy", "", "", "", "", default, false, true, false, false, false, false, false, children);
        return new UiHierarchy(root, 0, rawXml: "<hierarchy/>");
    }

    private static UiNode Node(string resourceId) =>
        new(0, "android.widget.Button", "pkg", resourceId, "Upload Short", "", new UiBounds(556, 2147, 1048, 2252), true, true, false, false, false, false, false, []);

    private static ReleaseSchedule ScheduleAt(DateTimeOffset publishAt) => ReleaseSchedule.Create(publishAt, _now).Value;

    /// <summary>A schedule 30 minutes ahead, expressed in the PC's zone (UTC here).</summary>
    private static ReleaseSchedule ScheduleInHalfAnHour() => ScheduleAt(_now.AddMinutes(30));

    private static ReleaseAuthorization Issue(ReleaseSchedule schedule, DateTimeOffset now)
    {
        var observed = TimeZoneInfo.ConvertTime(schedule.PublishAt, _denver).DateTime;
        var result = ReleaseAuthorization.TryIssue(schedule, observed, _denver, now);
        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        return result.Value;
    }

    private static (UiDriver Driver, FakeAdbClient Adb, FakeClock Clock) BuildDriver(params UiNode[] screen)
    {
        var adb = new FakeAdbClient();
        for (var i = 0; i < 6; i++)
        {
            adb.EnqueueHierarchy(Hierarchy(screen));
        }

        var clock = new FakeClock(_now);
        var driver = new UiDriver(adb, clock, SelectorCatalog.Parse(CatalogJson).Value, Serial, NullLogger<UiDriver>.Instance);
        return (driver, adb, clock);
    }

    // ---- layer 1: the selector flag and loader validation ------------------------------------------------------

    [Fact]
    public void Parse_ReleaseControlOnAForbiddenIdSelector_IsAccepted()
    {
        var catalog = SelectorCatalog.Parse(CatalogJson).Value;

        catalog.GetSelector("details.uploadButton").ReleaseControl.ShouldBeTrue();
        catalog.GetSelector("details.otherForbidden").ReleaseControl.ShouldBeFalse();
    }

    [Fact]
    public void Parse_ReleaseControlOnASelectorThatIsNotForbidden_IsRejected()
    {
        var result = SelectorCatalog.Parse("""
            { "schemaVersion": 1, "app": "t", "selectors": { "x": { "releaseControl": true, "strategies": [{ "resourceId": "x" }] } }, "screens": {} }
            """);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.CatalogInvalid);
    }

    [Theory]
    [InlineData("""{ "resourceId": "x", "index": 1 }""")]
    [InlineData("""{ "nafRowIndex": 1, "containerResourceId": "c" }""")]
    [InlineData("""{ "resourceId": "x", "minHeight": 10 }""")]
    [InlineData("""{ "textRegex": "^Upload" }""")]
    [InlineData("""{ "contentDescRegex": "^Upload" }""")]
    [InlineData("""{ "className": "android.widget.Button" }""")]
    public void Parse_ReleaseControlWithAPositionalOrPatternStrategy_IsRejected(string strategy)
    {
        var result = SelectorCatalog.Parse(
            $$"""{ "schemaVersion": 1, "app": "t", "selectors": { "x": { "forbidden": true, "releaseControl": true, "strategies": [{{strategy}}] } }, "screens": {} }""");

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe(AutomationErrorCodes.CatalogInvalid);
    }

    [Fact]
    public void Parse_ReleaseControlWithOneGoodAndOneRegexStrategy_IsRejected()
    {
        var result = SelectorCatalog.Parse("""
            { "schemaVersion": 1, "app": "t", "selectors": { "x": { "forbidden": true, "releaseControl": true,
              "strategies": [{ "resourceId": "x" }, { "textRegex": "^Upload" }] } }, "screens": {} }
            """);

        result.IsFailure.ShouldBeTrue();
    }

    // ---- layer 3: the token -------------------------------------------------------------------------------------

    [Fact]
    public void TryIssue_ObservedWallClockMatchesTheScheduleInThePhoneZone_Succeeds()
    {
        var schedule = ScheduleInHalfAnHour();
        var observed = TimeZoneInfo.ConvertTime(schedule.PublishAt, _denver).DateTime;

        var result = ReleaseAuthorization.TryIssue(schedule, observed, _denver, _now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ScheduledFor.ShouldBe(schedule.PublishAt);
        result.Value.IsConsumed.ShouldBeFalse();
    }

    [Fact]
    public void TryIssue_ObservedMinuteDiffersByOne_IsRefused()
    {
        var schedule = ScheduleInHalfAnHour();
        var observed = TimeZoneInfo.ConvertTime(schedule.PublishAt, _denver).DateTime.AddMinutes(1);

        ReleaseAuthorization.TryIssue(schedule, observed, _denver, _now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void TryIssue_ObservedTimeIsThePcWallClockNotThePhoneWallClock_IsRefused()
    {
        // The classic mistake: typing the PC's local time on a phone in another zone.
        var schedule = ScheduleInHalfAnHour();

        ReleaseAuthorization.TryIssue(schedule, schedule.PublishAt.DateTime, _denver, _now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void TryIssue_LeadTimeNoLongerHolds_IsRefused()
    {
        var schedule = ScheduleAt(_now.AddMinutes(16));
        var observed = TimeZoneInfo.ConvertTime(schedule.PublishAt, _denver).DateTime;

        ReleaseAuthorization.TryIssue(schedule, observed, _denver, _now.AddMinutes(2)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void TryIssue_AmbiguousLocalTime_IsRefused()
    {
        // 2027-11-07 01:30 happens twice in Denver (clocks go back at 02:00 MDT); a read-back of it cannot prove which one it is.
        var publishAt = new DateTimeOffset(2027, 11, 7, 1, 30, 0, TimeSpan.FromHours(-6));
        var now = publishAt.AddHours(-3);
        var schedule = ReleaseSchedule.Create(publishAt, now).Value;

        ReleaseAuthorization.TryIssue(schedule, new DateTime(2027, 11, 7, 1, 30, 0, DateTimeKind.Unspecified), _denver, now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void TryIssue_InvalidLocalTime_IsRefused()
    {
        // 2027-03-14 02:30 does not exist in Denver (clocks jump 02:00 -> 03:00).
        var publishAt = new DateTimeOffset(2027, 3, 14, 9, 30, 0, TimeSpan.Zero);
        var now = publishAt.AddHours(-3);
        var schedule = ReleaseSchedule.Create(publishAt, now).Value;

        ReleaseAuthorization.TryIssue(schedule, new DateTime(2027, 3, 14, 2, 30, 0, DateTimeKind.Unspecified), _denver, now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ReleaseAuthorization_HasNoPublicConstructor()
    {
        typeof(ReleaseAuthorization).GetConstructors().ShouldBeEmpty();
        typeof(ReleaseAuthorization).IsSealed.ShouldBeTrue();
    }

    // ---- layer 2: the driver -----------------------------------------------------------------------------------

    [Fact]
    public async Task TapAuthorizedAsync_FreshAuthorizationOnAReleaseControl_TapsExactlyOnce()
    {
        var (driver, adb, clock) = BuildDriver(Node("upload_bottom_button"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);

        var result = await driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue(result.IsFailure ? result.Error.ToString() : string.Empty);
        adb.Taps.ShouldHaveSingleItem();
        adb.Taps[0].ShouldBe(new UiBounds(556, 2147, 1048, 2252).Center);
        authorization.IsConsumed.ShouldBeTrue();
    }

    [Fact]
    public async Task TapAuthorizedAsync_SecondUseOfTheSameAuthorization_ThrowsAndSendsNothing()
    {
        var (driver, adb, clock) = BuildDriver(Node("upload_bottom_button"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);
        await driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None);
        var callsAfterFirst = adb.CallLog.Count;

        await Should.ThrowAsync<ForbiddenActionException>(
            () => driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None));

        adb.CallLog.Count.ShouldBe(callsAfterFirst);
        adb.Taps.Count.ShouldBe(1);
    }

    [Fact]
    public async Task TapAuthorizedAsync_AuthorizationOlderThanSixtySeconds_ThrowsBeforeAnyAdbCall()
    {
        var (driver, adb, clock) = BuildDriver(Node("upload_bottom_button"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);
        clock.Advance(TimeSpan.FromSeconds(60));

        await Should.ThrowAsync<ForbiddenActionException>(
            () => driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
        authorization.IsConsumed.ShouldBeFalse();
    }

    [Fact]
    public async Task TapAuthorizedAsync_AuthorizationFiftyNineSecondsOld_StillTaps()
    {
        var (driver, adb, clock) = BuildDriver(Node("upload_bottom_button"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);
        clock.Advance(TimeSpan.FromSeconds(59));

        var result = await driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        adb.Taps.Count.ShouldBe(1);
    }

    [Fact]
    public async Task TapAuthorizedAsync_ScheduleNowLessThanFifteenMinutesAway_ThrowsBeforeAnyAdbCall()
    {
        var (driver, adb, clock) = BuildDriver(Node("upload_bottom_button"));
        var authorization = Issue(ScheduleAt(_now.AddMinutes(15).AddSeconds(30)), clock.UtcNow);
        clock.Advance(TimeSpan.FromSeconds(45)); // still fresh (< 60 s) but the lead time has dropped below 15 minutes

        await Should.ThrowAsync<ForbiddenActionException>(
            () => driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
        authorization.IsConsumed.ShouldBeFalse();
    }

    [Theory]
    [InlineData("details.otherForbidden")]
    [InlineData("details.plain")]
    public async Task TapAuthorizedAsync_SelectorIsNotAReleaseControl_ThrowsBeforeAnyAdbCall(string selector)
    {
        var (driver, adb, clock) = BuildDriver(Node("other_forbidden"), Node("plain"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);

        await Should.ThrowAsync<ForbiddenActionException>(() => driver.TapAuthorizedAsync(selector, authorization, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
        authorization.IsConsumed.ShouldBeFalse();
    }

    [Fact]
    public async Task TapAuthorizedAsync_NullAuthorization_ThrowsBeforeAnyAdbCall()
    {
        var (driver, adb, _) = BuildDriver(Node("upload_bottom_button"));

        await Should.ThrowAsync<ArgumentNullException>(() => driver.TapAuthorizedAsync("details.uploadButton", null!, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
    }

    [Fact]
    public async Task TapAuthorizedAsync_ButtonNotOnScreen_FailsWithoutTappingAndKeepsTheAuthorizationUnused()
    {
        var (driver, adb, clock) = BuildDriver(Node("something_else"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);

        var result = await driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None);

        result.IsFailure.ShouldBeTrue();
        adb.Taps.ShouldBeEmpty();
        authorization.IsConsumed.ShouldBeFalse();
    }

    [Fact]
    public async Task TapAuthorizedAsync_TapCallFails_AuthorizationIsConsumedSoItCanNeverRetap()
    {
        var (driver, adb, clock) = BuildDriver(Node("upload_bottom_button"));
        var authorization = Issue(ScheduleInHalfAnHour(), clock.UtcNow);
        adb.FailNext(nameof(IAdbClient.SendTapAsync), new Error("Adb.Failed", "boom"));

        var first = await driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None);
        first.IsFailure.ShouldBeTrue();
        authorization.IsConsumed.ShouldBeTrue();

        await Should.ThrowAsync<ForbiddenActionException>(
            () => driver.TapAuthorizedAsync("details.uploadButton", authorization, CancellationToken.None));
        adb.Taps.Count.ShouldBe(1);
    }

    [Fact]
    public async Task TapAsync_ReleaseControlSelector_StillThrowsBeforeAnyAdbCall()
    {
        var (driver, adb, _) = BuildDriver(Node("upload_bottom_button"));

        await Should.ThrowAsync<ForbiddenActionException>(() => driver.TapAsync("details.uploadButton", CancellationToken.None));
        await Should.ThrowAsync<ForbiddenActionException>(
            () => driver.TypeIntoAsync("details.uploadButton", "x", replaceExisting: false, CancellationToken.None));

        adb.CallLog.ShouldBeEmpty();
    }
}
