using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Presentation.Tests;

/// <summary>Covers <see cref="ScheduleReleaseViewModel" /> (FR-20, docs/plan/12 §2/§4): the Prepare page's
/// "Schedule YouTube release" section — availability, the PC-time-zone interpretation of the picked date
/// and time, the 15-minute rule, DST gaps, and which finish each platform gets.</summary>
public sealed class ScheduleReleaseViewModelTests
{
    private sealed class FakeRegistry(params PlatformCapabilities[] capabilities) : IPlatformAutomationRegistry
    {
        public Result<IMobilePlatformAutomation> Get(Platform platform) => new Error("Platform.NotRegistered", "not registered");

        public IReadOnlyList<PlatformCapabilities> All() => capabilities;
    }

    private sealed class FixedZone(TimeZoneInfo zone) : ILocalTimeZone
    {
        public TimeZoneInfo Zone => zone;
    }

    private static PlatformCapabilities Capabilities(Platform platform, bool supportsDrafts, bool scheduled = false) => new(
        platform,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: platform == Platform.YouTube,
        SupportsDrafts: supportsDrafts,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: new VideoConstraints(["mp4"], TimeSpan.FromSeconds(180), 2_000_000_000, 240, AspectRatio.FromDimensions(9, 16), true),
        SupportsScheduledRelease: scheduled);

    private static readonly TimeZoneInfo _denver = TimeZoneInfo.FindSystemTimeZoneById("Mountain Standard Time");

    private sealed class Fixture
    {
        public Fixture(DateTimeOffset? now = null, TimeZoneInfo? zone = null, bool youTubeSupportsSchedule = true)
        {
            Clock = new FakeClock(now ?? new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));
            Selection = new PlatformSelectionViewModel(
                new FakeRegistry(
                    Capabilities(Platform.YouTube, supportsDrafts: false, scheduled: youTubeSupportsSchedule),
                    Capabilities(Platform.Instagram, supportsDrafts: true),
                    Capabilities(Platform.TikTok, supportsDrafts: true)),
                new FakeSettingsStore());
            Schedule = new ScheduleReleaseViewModel(Selection, Clock, new FixedZone(zone ?? _denver));
        }

        public FakeClock Clock { get; }

        public PlatformSelectionViewModel Selection { get; }

        public ScheduleReleaseViewModel Schedule { get; }

        public void Pick(int year, int month, int day, int hour, int minute)
        {
            Schedule.IsScheduleReleaseEnabled = true;
            Schedule.ReleaseDate = new DateTimeOffset(year, month, day, 0, 0, 0, TimeSpan.Zero);
            Schedule.ReleaseTime = new TimeSpan(hour, minute, 0);
        }
    }

    [Fact]
    public void Constructor_ToggleStartsOff_AndNothingIsActive()
    {
        var f = new Fixture();

        f.Schedule.IsScheduleReleaseEnabled.ShouldBeFalse();
        f.Schedule.IsActive.ShouldBeFalse();
        f.Schedule.IsValid.ShouldBeTrue();
        f.Schedule.ReleaseValidationMessage.ShouldBeEmpty();
        f.Schedule.ReleaseText.ShouldBeNull();
        f.Schedule.CreateSchedule().ShouldBeNull();
    }

    [Fact]
    public void IsAvailable_TrueOnlyWhileYouTubeIsSelected()
    {
        var f = new Fixture();
        f.Schedule.IsAvailable.ShouldBeTrue();

        f.Selection.SelectPlatform(Platform.TikTok);
        f.Schedule.IsAvailable.ShouldBeFalse();

        f.Selection.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected = true;
        f.Schedule.IsAvailable.ShouldBeTrue();
    }

    [Fact]
    public void IsAvailable_FalseWhenYouTubeCannotScheduleYet()
    {
        var f = new Fixture(youTubeSupportsSchedule: false);

        f.Schedule.IsAvailable.ShouldBeFalse();
        f.Schedule.IsScheduleReleaseEnabled = true;
        f.Schedule.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void IsAvailable_RaisesPropertyChanged_WhenSelectionChanges()
    {
        var f = new Fixture();
        var raised = new List<string?>();
        f.Schedule.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        f.Selection.SelectPlatform(Platform.Instagram);

        raised.ShouldContain(nameof(ScheduleReleaseViewModel.IsAvailable));
        raised.ShouldContain(nameof(ScheduleReleaseViewModel.IsActive));
    }

    [Fact]
    public void ToggleOnWithoutADate_IsInvalid_AndAsksForOne()
    {
        var f = new Fixture();

        f.Schedule.IsScheduleReleaseEnabled = true;

        f.Schedule.IsActive.ShouldBeTrue();
        f.Schedule.IsValid.ShouldBeFalse();
        f.Schedule.ReleaseValidationMessage.ShouldContain("date");
        f.Schedule.CreateSchedule()!.Value.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ReleaseAt_InterpretsDateAndTimeInThePcTimeZone()
    {
        var f = new Fixture();

        f.Pick(2026, 12, 10, 21, 30);

        // 21:30 on 10 Dec in Denver (UTC-7).
        f.Schedule.ReleaseAt.ShouldBe(new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.FromHours(-7)));
        f.Schedule.ReleaseAt!.Value.UtcDateTime.ShouldBe(new DateTime(2026, 12, 11, 4, 30, 0, DateTimeKind.Utc));
        f.Schedule.IsValid.ShouldBeTrue();
        f.Schedule.ReleaseValidationMessage.ShouldBeEmpty();
    }

    [Fact]
    public void ReleaseAt_IgnoresTheTimeOfDayPartOfThePickedDate()
    {
        var f = new Fixture();

        f.Schedule.IsScheduleReleaseEnabled = true;
        f.Schedule.ReleaseDate = new DateTimeOffset(2026, 12, 10, 15, 45, 0, TimeSpan.FromHours(-7));
        f.Schedule.ReleaseTime = new TimeSpan(9, 5, 0);

        f.Schedule.ReleaseAt.ShouldBe(new DateTimeOffset(2026, 12, 10, 9, 5, 0, TimeSpan.FromHours(-7)));
    }

    [Fact]
    public void CreateSchedule_Valid_ReturnsTheDomainScheduleWithPcOffset()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 10, 21, 30);

        var result = f.Schedule.CreateSchedule();

        result.ShouldNotBeNull();
        result.Value.IsSuccess.ShouldBeTrue();
        result.Value.Value.PublishAt.ShouldBe(new DateTimeOffset(2026, 12, 10, 21, 30, 0, TimeSpan.FromHours(-7)));
    }

    [Fact]
    public void ReleaseLessThanFifteenMinutesAhead_IsInvalid_AndNamesTheRule()
    {
        // 12:00Z is 05:00 in Denver; 05:10 is 10 minutes ahead.
        var f = new Fixture();
        f.Pick(2026, 12, 3, 5, 10);

        f.Schedule.IsValid.ShouldBeFalse();
        f.Schedule.ReleaseValidationMessage.ShouldContain("15 minutes");
        f.Schedule.CreateSchedule()!.Value.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void ReleaseExactlyFifteenMinutesAhead_IsValid()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 3, 5, 15);

        f.Schedule.IsValid.ShouldBeTrue();
        f.Schedule.CreateSchedule()!.Value.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Refresh_ReEvaluatesAgainstTheClock_WhenTimePassesWithoutAnyInput()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 3, 5, 30);
        f.Schedule.IsValid.ShouldBeTrue();
        var raised = new List<string?>();
        f.Schedule.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        f.Clock.Advance(TimeSpan.FromMinutes(20));
        f.Schedule.Refresh();

        f.Schedule.IsValid.ShouldBeFalse();
        raised.ShouldContain(nameof(ScheduleReleaseViewModel.ReleaseValidationMessage));
        raised.ShouldContain(nameof(ScheduleReleaseViewModel.IsValid));
        f.Schedule.CreateSchedule()!.Value.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void CreateSchedule_ReEvaluatesAtCallTime_EvenWithoutRefresh()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 3, 5, 30);
        f.Clock.Advance(TimeSpan.FromMinutes(20));

        f.Schedule.CreateSchedule()!.Value.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void LocalTimeInTheSpringForwardGap_IsRejected()
    {
        // US Mountain: 2027-03-14 02:00 jumps to 03:00, so 02:30 does not exist.
        var f = new Fixture(now: new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero));
        f.Pick(2027, 3, 14, 2, 30);

        f.Schedule.ReleaseAt.ShouldBeNull();
        f.Schedule.IsValid.ShouldBeFalse();
        f.Schedule.ReleaseValidationMessage.ShouldContain("does not exist");
        f.Schedule.CreateSchedule()!.Value.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void LocalTimeJustAfterTheGap_IsAccepted_WithTheSummerOffset()
    {
        var f = new Fixture(now: new DateTimeOffset(2027, 3, 1, 0, 0, 0, TimeSpan.Zero));
        f.Pick(2027, 3, 14, 3, 0);

        f.Schedule.ReleaseAt.ShouldBe(new DateTimeOffset(2027, 3, 14, 3, 0, 0, TimeSpan.FromHours(-6)));
        f.Schedule.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void TimeZoneCaption_NamesThePcTimeZone()
    {
        var f = new Fixture();

        f.Schedule.TimeZoneCaption.ShouldContain(_denver.DisplayName);
        f.Schedule.TimeZoneCaption.ShouldContain("-07:00");
    }

    [Fact]
    public void MinReleaseDate_IsTodayInThePcTimeZone_NotTodayInUtc()
    {
        // 03:00Z on 4 Dec is still the evening of 3 Dec in Denver.
        var f = new Fixture(now: new DateTimeOffset(2026, 12, 4, 3, 0, 0, TimeSpan.Zero));

        f.Schedule.MinReleaseDate.Date.ShouldBe(new DateTime(2026, 12, 3));
        f.Schedule.MinReleaseDate.Offset.ShouldBe(TimeSpan.FromHours(-7));
        // A calendar compares instants: the picker's lower bound must not be later than today's local midnight.
        f.Schedule.MinReleaseDate.ShouldBe(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.FromHours(-7)));
    }

    [Fact]
    public void ReleaseText_ShowsTheLocalDateAndTime_WhenActiveAndValid()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 10, 21, 30);

        f.Schedule.ReleaseText.ShouldBe("Thu, Dec 10, 2026 9:30 PM");
    }

    [Fact]
    public void FinishFor_ActiveSchedule_OnlyYouTubeGetsScheduleRelease()
    {
        var f = new Fixture();
        f.Selection.SelectAllPlatforms();
        f.Pick(2026, 12, 10, 21, 30);

        f.Schedule.FinishFor(Platform.YouTube).ShouldBe(RunFinish.ScheduleRelease);
        f.Schedule.FinishFor(Platform.Instagram).ShouldBe(RunFinish.StopAtReview);
        f.Schedule.FinishFor(Platform.TikTok).ShouldBe(RunFinish.StopAtReview);
    }

    [Fact]
    public void FinishFor_OtherPlatformsKeepTheUsersChosenFinish()
    {
        var f = new Fixture();
        f.Selection.SelectPlatform(Platform.Instagram);
        f.Selection.Platforms.Single(p => p.Platform == Platform.YouTube).IsSelected = true;
        f.Selection.Platforms.Single(p => p.Platform == Platform.TikTok).IsSelected = true;
        f.Pick(2026, 12, 10, 21, 30);

        // YouTube cannot save a draft, so CanSaveDraft is false and Finish stays StopAtReview.
        f.Schedule.FinishFor(Platform.Instagram).ShouldBe(f.Selection.Finish);
    }

    [Fact]
    public void FinishFor_ToggleOff_ReturnsTheUsersFinish()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 10, 21, 30);
        f.Schedule.IsScheduleReleaseEnabled = false;

        f.Schedule.FinishFor(Platform.YouTube).ShouldBe(RunFinish.StopAtReview);
        f.Schedule.CreateSchedule().ShouldBeNull();
    }

    [Fact]
    public void FinishFor_YouTubeNotSelected_ReturnsTheUsersFinish_EvenWithToggleOn()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 10, 21, 30);
        f.Selection.SelectPlatform(Platform.Instagram);
        f.Selection.Finish = RunFinish.SaveDraft;

        f.Schedule.IsActive.ShouldBeFalse();
        f.Schedule.FinishFor(Platform.Instagram).ShouldBe(RunFinish.SaveDraft);
        f.Schedule.CreateSchedule().ShouldBeNull();
        f.Schedule.IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Warning_StatesTheAppTapsUploadShortAndTheShortStaysNonPublic()
    {
        ScheduleReleaseViewModel.WarningText.ShouldContain("Upload Short");
        ScheduleReleaseViewModel.WarningText.ShouldContain("itself");
        ScheduleReleaseViewModel.WarningText.ShouldContain("not public");
    }

    [Fact]
    public void Statements_ScheduleOff_KeepTheStopAtReviewCopy()
    {
        var f = new Fixture();

        f.Selection.IntroStatement.ShouldContain("you press Publish yourself");
        f.Selection.ReviewSafetyStatement.ShouldContain("Nothing is ever published by this app.");
    }

    [Fact]
    public void Statements_ScheduleActive_SayTheAppSubmitsTheYouTubeShortAndNothingElseIsPublished_AndRevertWhenOff()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 10, 21, 30);

        f.Selection.IntroStatement.ShouldContain("submits the Short as scheduled");
        f.Selection.IntroStatement.ShouldNotContain("you press Publish yourself");
        f.Selection.ReviewSafetyStatement.ShouldContain("taps Upload Short itself");
        f.Selection.ReviewSafetyStatement.ShouldContain("Nothing else is published");
        f.Selection.ReviewSafetyStatement.ShouldNotContain("Nothing is ever published");

        f.Schedule.IsScheduleReleaseEnabled = false;

        f.Selection.ReviewSafetyStatement.ShouldContain("Nothing is ever published by this app.");
    }

    [Fact]
    public void Statements_ScheduleOnButYouTubeDeselected_RevertToTheDefaultCopy()
    {
        var f = new Fixture();
        f.Pick(2026, 12, 10, 21, 30);

        f.Selection.SelectPlatform(Platform.TikTok);

        f.Selection.ReviewSafetyStatement.ShouldContain("Nothing is ever published by this app.");
    }

    [Fact]
    public void Statements_Multi_ScheduleActive_NamesTheExceptionForYouTubeOnly()
    {
        var f = new Fixture();
        f.Selection.SelectAllPlatforms();
        f.Pick(2026, 12, 10, 21, 30);

        f.Selection.ReviewSafetyStatement.ShouldContain("except YouTube");
        f.Selection.ReviewSafetyStatement.ShouldContain("Nothing else is published");
    }
}
