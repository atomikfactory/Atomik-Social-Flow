namespace AtomikSocialFlow.Domain.Tests;

public sealed class ShortDraftReleaseTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 3, 20, 0, 0, TimeSpan.FromHours(-7));

    private static readonly PlatformCapabilities _scheduling = new(
        Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: false,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: VideoConstraintsTests.YouTubeShorts,
        SupportsScheduledRelease: true);

    private static readonly VideoAsset _video = new("C:\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(10), 1080, 1920, "mp4");

    private static ReleaseSchedule Schedule() => ReleaseSchedule.Create(_now.AddDays(1), _now).Value;

    private static Result<ShortDraft> Create(PlatformCapabilities capabilities, RunFinish finish, ReleaseSchedule? release) =>
        ShortDraft.Create(
            Platform.YouTube,
            _video,
            null,
            AudioMix.Default,
            PublishMetadata.Create("Title", "Description", capabilities).Value,
            capabilities,
            finish,
            release);

    [Fact]
    public void Create_ScheduleReleaseWithReleaseOnCapablePlatform_Succeeds()
    {
        var schedule = Schedule();

        var draft = Create(_scheduling, RunFinish.ScheduleRelease, schedule);

        draft.IsSuccess.ShouldBeTrue();
        draft.Value.Finish.ShouldBe(RunFinish.ScheduleRelease);
        draft.Value.Release.ShouldBe(schedule);
    }

    [Fact]
    public void Create_ScheduleReleaseWithoutRelease_FailsWithReleaseRequired()
    {
        Create(_scheduling, RunFinish.ScheduleRelease, null).Error.Code.ShouldBe("ShortDraft.ReleaseRequired");
    }

    [Fact]
    public void Create_ScheduleReleaseOnPlatformWithoutCapability_FailsWithScheduledReleaseNotSupported()
    {
        var unsupported = _scheduling with { SupportsScheduledRelease = false };

        Create(unsupported, RunFinish.ScheduleRelease, Schedule()).Error.Code.ShouldBe("ShortDraft.ScheduledReleaseNotSupported");
        Create(unsupported, RunFinish.ScheduleRelease, null).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(RunFinish.StopAtReview)]
    [InlineData(RunFinish.SaveDraft)]
    public void Create_ReleaseWithAnyOtherFinish_FailsWithReleaseNotExpected(RunFinish finish)
    {
        var capabilities = _scheduling with { SupportsDrafts = true };

        Create(capabilities, finish, Schedule()).Error.Code.ShouldBe("ShortDraft.ReleaseNotExpected");
    }

    [Fact]
    public void Create_StopAtReviewWithoutRelease_HasNoRelease()
    {
        var draft = Create(_scheduling, RunFinish.StopAtReview, null);

        draft.IsSuccess.ShouldBeTrue();
        draft.Value.Release.ShouldBeNull();
    }
}
