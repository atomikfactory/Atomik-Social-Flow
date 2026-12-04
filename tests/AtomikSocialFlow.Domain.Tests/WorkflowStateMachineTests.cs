namespace AtomikSocialFlow.Domain.Tests;

public sealed class WorkflowStateMachineTests
{
    private static readonly PlatformCapabilities _fullCapabilities = new(
        Platform.YouTube,
        SupportsMusicSelection: true,
        SupportsAudioMixing: true,
        SupportsTitle: true,
        SupportsDescription: true,
        SupportsDrafts: false,
        SupportsManualReview: true,
        TitleMaxLength: 100,
        DescriptionMaxLength: 5000,
        VideoConstraints: VideoConstraintsTests.YouTubeShorts);

    private static readonly PlatformCapabilities _noMusicNoAudioCapabilities = _fullCapabilities with
    {
        SupportsMusicSelection = false,
        SupportsAudioMixing = false,
    };

    private static readonly PlatformCapabilities _noAudioCapabilities = _fullCapabilities with { SupportsAudioMixing = false };

    private static readonly PlatformCapabilities _draftsCapabilities = _fullCapabilities with { SupportsDrafts = true };

    [Fact]
    public void Next_ReadyForReviewOnDraftSaved_ReachesDraftSavedOnlyWhenThePlatformSupportsDrafts()
    {
        // FR-13 (2026-09-22): the only automated transition past the review screen, and never a publish.
        WorkflowStateMachine.Next(WorkflowState.ReadyForReview, WorkflowTrigger.DraftSaved, _draftsCapabilities).Value.ShouldBe(WorkflowState.DraftSaved);
        WorkflowStateMachine.Next(WorkflowState.ReadyForReview, WorkflowTrigger.DraftSaved, _fullCapabilities).IsFailure.ShouldBeTrue();
        WorkflowStateMachine.Next(WorkflowState.DraftSaved, WorkflowTrigger.UserMarkedPublished, _draftsCapabilities).IsFailure.ShouldBeTrue();
        WorkflowStateMachine.Next(WorkflowState.MetadataEntry, WorkflowTrigger.DraftSaved, _draftsCapabilities).IsFailure.ShouldBeTrue();
    }

    private static readonly PlatformCapabilities _schedulingCapabilities = _fullCapabilities with { SupportsScheduledRelease = true };

    [Fact]
    public void Next_ReadyForReviewOnReleaseScheduled_ReachesReleaseScheduledOnlyWhenThePlatformSupportsScheduledRelease()
    {
        // FR-20 (docs/plan/12): the one guarded exception that follows the review screen.
        WorkflowStateMachine.Next(WorkflowState.ReadyForReview, WorkflowTrigger.ReleaseScheduled, _schedulingCapabilities).Value.ShouldBe(WorkflowState.ReleaseScheduled);
        WorkflowStateMachine.Next(WorkflowState.ReadyForReview, WorkflowTrigger.ReleaseScheduled, _fullCapabilities).IsFailure.ShouldBeTrue();
        WorkflowStateMachine.Next(WorkflowState.ReadyForReview, WorkflowTrigger.ReleaseScheduled, _draftsCapabilities).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Next_ReleaseScheduled_IsUnreachableFromAnyOtherStateOrTrigger()
    {
        var everything = _schedulingCapabilities with { SupportsDrafts = true };
        foreach (var from in Enum.GetValues<WorkflowState>())
        {
            foreach (var trigger in Enum.GetValues<WorkflowTrigger>())
            {
                var result = WorkflowStateMachine.Next(from, trigger, everything);
                if (result.IsSuccess && result.Value == WorkflowState.ReleaseScheduled)
                {
                    from.ShouldBe(WorkflowState.ReadyForReview);
                    trigger.ShouldBe(WorkflowTrigger.ReleaseScheduled);
                }
            }
        }
    }

    [Fact]
    public void Next_ReleaseScheduled_IsTerminal()
    {
        foreach (var trigger in Enum.GetValues<WorkflowTrigger>())
        {
            WorkflowStateMachine.Next(WorkflowState.ReleaseScheduled, trigger, _schedulingCapabilities with { SupportsDrafts = true }).IsFailure.ShouldBeTrue();
        }
    }

    [Fact]
    public void Next_ReadyForReview_OnlySuccessorsAreManualPublishDraftSavedAndReleaseScheduledGatedByCapabilities()
    {
        var everything = _schedulingCapabilities with { SupportsDrafts = true };
        var successors = Enum.GetValues<WorkflowTrigger>()
            .Select(t => (Trigger: t, Result: WorkflowStateMachine.Next(WorkflowState.ReadyForReview, t, everything)))
            .Where(x => x.Result.IsSuccess)
            .ToDictionary(x => x.Trigger, x => x.Result.Value);

        successors.Count.ShouldBe(3);
        successors[WorkflowTrigger.UserMarkedPublished].ShouldBe(WorkflowState.ManualPublish);
        successors[WorkflowTrigger.DraftSaved].ShouldBe(WorkflowState.DraftSaved);
        successors[WorkflowTrigger.ReleaseScheduled].ShouldBe(WorkflowState.ReleaseScheduled);
    }

    public static TheoryData<WorkflowState, WorkflowTrigger, WorkflowState> ValidTransitions => new()
    {
        { WorkflowState.Disconnected, WorkflowTrigger.DeviceDetected, WorkflowState.DeviceConnected },
        { WorkflowState.DeviceConnected, WorkflowTrigger.VideoValidated, WorkflowState.VideoSelected },
        { WorkflowState.VideoSelected, WorkflowTrigger.TransferCompleted, WorkflowState.VideoTransferred },
        { WorkflowState.VideoTransferred, WorkflowTrigger.AppOpened, WorkflowState.PlatformAppOpened },
        { WorkflowState.PlatformAppOpened, WorkflowTrigger.CreatorOpened, WorkflowState.CreatorOpened },
        { WorkflowState.CreatorOpened, WorkflowTrigger.VideoPicked, WorkflowState.VideoSelectedInPlatform },
        { WorkflowState.VideoSelectedInPlatform, WorkflowTrigger.MusicStepEntered, WorkflowState.MusicSelection },
        { WorkflowState.MusicSelection, WorkflowTrigger.MusicSelected, WorkflowState.AudioConfiguration },
        { WorkflowState.AudioConfiguration, WorkflowTrigger.AudioConfigured, WorkflowState.MetadataEntry },
        { WorkflowState.MetadataEntry, WorkflowTrigger.MetadataEntered, WorkflowState.ReadyForReview },
        { WorkflowState.ReadyForReview, WorkflowTrigger.UserMarkedPublished, WorkflowState.ManualPublish },
    };

    [Theory]
    [MemberData(nameof(ValidTransitions))]
    public void Next_ValidTransition_ReturnsExpectedState(WorkflowState from, WorkflowTrigger trigger, WorkflowState expected)
    {
        var result = WorkflowStateMachine.Next(from, trigger, _fullCapabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData(WorkflowState.Disconnected, WorkflowTrigger.VideoValidated)]
    [InlineData(WorkflowState.ReadyForReview, WorkflowTrigger.MetadataEntered)]
    [InlineData(WorkflowState.ManualPublish, WorkflowTrigger.UserMarkedPublished)]
    [InlineData(WorkflowState.MusicSelection, WorkflowTrigger.DeviceDetected)]
    public void Next_InvalidTransition_ReturnsError(WorkflowState from, WorkflowTrigger trigger)
    {
        var result = WorkflowStateMachine.Next(from, trigger, _fullCapabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Workflow.InvalidTransition");
    }

    [Fact]
    public void Next_MusicStepEntered_NoMusicOrAudioSupport_SkipsToMetadataEntry()
    {
        var result = WorkflowStateMachine.Next(WorkflowState.VideoSelectedInPlatform, WorkflowTrigger.MusicStepEntered, _noMusicNoAudioCapabilities);

        result.Value.ShouldBe(WorkflowState.MetadataEntry);
    }

    [Fact]
    public void Next_MusicStepEntered_NoMusicButAudioSupported_SkipsToAudioConfiguration()
    {
        var capabilities = _fullCapabilities with { SupportsMusicSelection = false };

        var result = WorkflowStateMachine.Next(WorkflowState.VideoSelectedInPlatform, WorkflowTrigger.MusicStepEntered, capabilities);

        result.Value.ShouldBe(WorkflowState.AudioConfiguration);
    }

    [Fact]
    public void Next_MusicSelected_AudioNotSupported_SkipsToMetadataEntry()
    {
        var result = WorkflowStateMachine.Next(WorkflowState.MusicSelection, WorkflowTrigger.MusicSelected, _noAudioCapabilities);

        result.Value.ShouldBe(WorkflowState.MetadataEntry);
    }

    [Fact]
    public void Next_MusicSkipped_GoesStraightToMetadataEntry_EvenWhenAudioMixingIsSupported()
    {
        // docs/plan/11 (2026-09-28): a music step recovered by leaving the picker skips the audio mix
        // too (there is no added music to balance), regardless of SupportsAudioMixing.
        var result = WorkflowStateMachine.Next(WorkflowState.MusicSelection, WorkflowTrigger.MusicSkipped, _fullCapabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(WorkflowState.MetadataEntry);
    }

    [Fact]
    public void Next_MusicSkipped_AudioMixingNotSupported_StillGoesToMetadataEntry()
    {
        var result = WorkflowStateMachine.Next(WorkflowState.MusicSelection, WorkflowTrigger.MusicSkipped, _noAudioCapabilities);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(WorkflowState.MetadataEntry);
    }

    [Fact]
    public void Next_MusicSkipped_FromAnyOtherState_IsInvalidTransition()
    {
        var result = WorkflowStateMachine.Next(WorkflowState.AudioConfiguration, WorkflowTrigger.MusicSkipped, _fullCapabilities);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Workflow.InvalidTransition");
    }

    [Fact]
    public void Next_OnlyUserMarkedPublishedReachesManualPublish()
    {
        foreach (var trigger in Enum.GetValues<WorkflowTrigger>())
        {
            var result = WorkflowStateMachine.Next(WorkflowState.ReadyForReview, trigger, _fullCapabilities);

            if (trigger == WorkflowTrigger.UserMarkedPublished)
            {
                result.Value.ShouldBe(WorkflowState.ManualPublish);
            }
            else
            {
                result.IsFailure.ShouldBeTrue();
            }
        }
    }

    [Fact]
    public void Next_ReadyForReview_HasNoAutomatedSuccessor()
    {
        // _fullCapabilities offers neither drafts nor scheduled release, so DraftSaved/ReleaseScheduled are refused too.
        var automatedTriggers = Enum.GetValues<WorkflowTrigger>().Where(t => t != WorkflowTrigger.UserMarkedPublished);

        foreach (var trigger in automatedTriggers)
        {
            WorkflowStateMachine.Next(WorkflowState.ReadyForReview, trigger, _fullCapabilities).IsFailure.ShouldBeTrue();
        }
    }

    [Fact]
    public void Next_NoTriggerReachesManualPublishExceptUserMarkedPublished()
    {
        foreach (var from in Enum.GetValues<WorkflowState>())
        {
            foreach (var trigger in Enum.GetValues<WorkflowTrigger>())
            {
                if (trigger == WorkflowTrigger.UserMarkedPublished)
                {
                    continue;
                }

                var result = WorkflowStateMachine.Next(from, trigger, _fullCapabilities);
                if (result.IsSuccess)
                {
                    result.Value.ShouldNotBe(WorkflowState.ManualPublish);
                }
            }
        }
    }
}

public sealed class ManualActionRequestTests
{
    [Fact]
    public void Constructor_StoresAllFields()
    {
        var request = new ManualActionRequest(
            ManualActionKind.SelectMusic,
            "Select music",
            "Search for Atomik Circus - My Song",
            "Atomik Circus - My Song",
            WorkflowState.MusicSelection);

        request.Kind.ShouldBe(ManualActionKind.SelectMusic);
        request.ResumeState.ShouldBe(WorkflowState.MusicSelection);
        request.ExpectedValue.ShouldBe("Atomik Circus - My Song");
    }
}

public sealed class WorkflowErrorTests
{
    [Fact]
    public void Constructor_StoresAllFields()
    {
        var error = new WorkflowError("Device.Lost", "Device disconnected.", WorkflowState.VideoTransferred, "C:\\diag\\1");

        error.Code.ShouldBe("Device.Lost");
        error.Step.ShouldBe(WorkflowState.VideoTransferred);
        error.DiagnosticsPath.ShouldBe("C:\\diag\\1");
    }
}

public sealed class WorkflowSnapshotTests
{
    [Fact]
    public void Constructor_StoresAllFields()
    {
        var runId = Guid.NewGuid();
        var video = new VideoAsset("C:\\v.mp4", "v.mp4", 1000, TimeSpan.FromSeconds(5), 1080, 1920, "mp4");
        var capabilities = new PlatformCapabilities(
            Platform.YouTube, true, true, true, true, false, true, 100, 5000, VideoConstraintsTests.YouTubeShorts);
        var metadata = PublishMetadata.Create("T", "D", capabilities).Value;
        var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, capabilities).Value;
        var updatedAt = DateTimeOffset.UtcNow;

        var snapshot = new WorkflowSnapshot(
            runId, WorkflowState.VideoTransferred, WorkflowStatus.Paused, draft, "SERIAL123", null, null, updatedAt);

        snapshot.RunId.ShouldBe(runId);
        snapshot.State.ShouldBe(WorkflowState.VideoTransferred);
        snapshot.Status.ShouldBe(WorkflowStatus.Paused);
        snapshot.DeviceSerial.ShouldBe("SERIAL123");
        snapshot.UpdatedAt.ShouldBe(updatedAt);
    }
}
