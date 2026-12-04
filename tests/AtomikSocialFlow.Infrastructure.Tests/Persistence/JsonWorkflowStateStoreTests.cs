using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Persistence;
using AtomikSocialFlow.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Tests.Persistence;

public sealed class JsonWorkflowStateStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeClock _clock = new();

    private string FilePath => Path.Combine(_directory, "workflow.json");

    private JsonWorkflowStateStore CreateStore() => new(FilePath, _clock, NullLogger<JsonWorkflowStateStore>.Instance);

    private static WorkflowSnapshot CreateSnapshot(Guid? runId = null, MusicSelection? music = null)
    {
        var capabilities = new PlatformCapabilities(
            Platform.YouTube, music is not null, true, true, true, true, true, 100, 5000,
            new VideoConstraints(["mp4"], TimeSpan.FromSeconds(180), 2_000_000_000, 720, AspectRatio.FromDimensions(9, 16), true));
        var video = new VideoAsset(@"C:\videos\clip.mp4", "clip.mp4", 1234, TimeSpan.FromSeconds(12), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("Title", "Description", capabilities).Value;
        var draft = ShortDraft.Create(Platform.YouTube, video, music, AudioMix.Default, metadata, capabilities).Value;

        return new WorkflowSnapshot(
            runId ?? Guid.NewGuid(),
            WorkflowState.MetadataEntry,
            WorkflowStatus.Paused,
            draft,
            "SERIAL1",
            new DeviceVideoReference("/sdcard/clip.mp4", "42", "content://media/42", 1234),
            new ManualActionRequest(ManualActionKind.SelectMusic, "Pick music", "Select the track", "Atomik Circus - My Song", WorkflowState.MusicSelection),
            DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task LoadLatestAsync_NoFile_ReturnsNull()
    {
        var store = CreateStore();

        var result = await store.LoadLatestAsync(TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBeNull();
    }

    [Fact]
    public async Task SaveAsync_ThenLoadLatestAsync_RoundTrips()
    {
        var store = CreateStore();
        var snapshot = CreateSnapshot();

        await store.SaveAsync(snapshot, TestContext.Current.CancellationToken);
        var reloaded = CreateStore();
        var result = await reloaded.LoadLatestAsync(TestContext.Current.CancellationToken);

        result.Value.ShouldNotBeNull();
        result.Value!.RunId.ShouldBe(snapshot.RunId);
        result.Value.State.ShouldBe(WorkflowState.MetadataEntry);
        result.Value.Status.ShouldBe(WorkflowStatus.Paused);
        result.Value.Draft.Video.FileName.ShouldBe("clip.mp4");
        result.Value.Draft.Metadata.Title.ShouldBe("Title");
        result.Value.DeviceSerial.ShouldBe("SERIAL1");
        result.Value.PendingAction.ShouldNotBeNull();
        result.Value.PendingAction!.Kind.ShouldBe(ManualActionKind.SelectMusic);
    }

    [Fact]
    public async Task SaveAsync_SnapshotWithMusicSelection_RoundTripsTrack()
    {
        var store = CreateStore();
        var track = new MusicTrack("t1", "Atomik Circus", "My Song");
        var music = MusicSelection.Create(track, MusicSelectionMode.Automatic);
        var snapshot = CreateSnapshot(music: music);

        await store.SaveAsync(snapshot, TestContext.Current.CancellationToken);
        var result = await store.LoadLatestAsync(TestContext.Current.CancellationToken);

        result.Value!.Draft.Music.ShouldNotBeNull();
        result.Value.Draft.Music!.Track.Artist.ShouldBe("Atomik Circus");
        result.Value.Draft.Music.Mode.ShouldBe(MusicSelectionMode.Automatic);
    }

    [Fact]
    public async Task ClearAsync_MatchingRunId_DeletesFile()
    {
        var store = CreateStore();
        var snapshot = CreateSnapshot();
        await store.SaveAsync(snapshot, TestContext.Current.CancellationToken);

        await store.ClearAsync(snapshot.RunId, TestContext.Current.CancellationToken);

        var result = await store.LoadLatestAsync(TestContext.Current.CancellationToken);
        result.Value.ShouldBeNull();
        File.Exists(FilePath).ShouldBeFalse();
    }

    [Fact]
    public async Task ClearAsync_NonMatchingRunId_KeepsFile()
    {
        var store = CreateStore();
        var snapshot = CreateSnapshot();
        await store.SaveAsync(snapshot, TestContext.Current.CancellationToken);

        await store.ClearAsync(Guid.NewGuid(), TestContext.Current.CancellationToken);

        var result = await store.LoadLatestAsync(TestContext.Current.CancellationToken);
        result.Value.ShouldNotBeNull();
        File.Exists(FilePath).ShouldBeTrue();
    }

    private static WorkflowSnapshot CreateScheduledSnapshot(DateTimeOffset publishAt)
    {
        var capabilities = new PlatformCapabilities(
            Platform.YouTube, false, true, true, true, true, true, 100, 5000,
            new VideoConstraints(["mp4"], TimeSpan.FromSeconds(180), 2_000_000_000, 720, AspectRatio.FromDimensions(9, 16), true),
            SupportsScheduledRelease: true);
        var video = new VideoAsset(@"C:ideos\clip.mp4", "clip.mp4", 1234, TimeSpan.FromSeconds(12), 1080, 1920, "mp4");
        var metadata = PublishMetadata.Create("Title", "Description", capabilities).Value;
        var release = ReleaseSchedule.Create(publishAt, publishAt.AddDays(-1)).Value;
        var draft = ShortDraft.Create(Platform.YouTube, video, null, AudioMix.Default, metadata, capabilities, RunFinish.ScheduleRelease, release).Value;
        return new WorkflowSnapshot(Guid.NewGuid(), WorkflowState.ReadyForReview, WorkflowStatus.Paused, draft, "SERIAL1", null, null, DateTimeOffset.UtcNow);
    }

    [Fact]
    public async Task SaveAsync_ScheduledReleaseSnapshot_RoundTripsFinishAndScheduleWithItsOffset()
    {
        // FR-20: the schedule survives a restart. It is far in the past by the time a real snapshot is reloaded,
        // so loading must not re-apply the 15-minute lead-time rule (the engine does that again at run time).
        var publishAt = new DateTimeOffset(2020, 12, 10, 21, 30, 0, TimeSpan.FromHours(-7));
        var store = CreateStore();
        await store.SaveAsync(CreateScheduledSnapshot(publishAt), TestContext.Current.CancellationToken);

        var result = await CreateStore().LoadLatestAsync(TestContext.Current.CancellationToken);

        result.Value.ShouldNotBeNull();
        result.Value!.Draft.Finish.ShouldBe(RunFinish.ScheduleRelease);
        result.Value.Draft.Release.ShouldNotBeNull();
        result.Value.Draft.Release!.PublishAt.ShouldBe(publishAt);
        result.Value.Draft.Release.PublishAt.Offset.ShouldBe(TimeSpan.FromHours(-7));
    }

    [Fact]
    public async Task LoadLatestAsync_SnapshotSavedBeforeScheduledRelease_LoadsWithNoRelease()
    {
        var store = CreateStore();
        await store.SaveAsync(CreateSnapshot(), TestContext.Current.CancellationToken);
        var root = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken))!;
        var data = root["data"]!.AsObject();
        foreach (var key in data.Select(p => p.Key).Where(k => k.Contains("release", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            data.Remove(key);
        }

        await File.WriteAllTextAsync(FilePath, root.ToJsonString(), TestContext.Current.CancellationToken);

        var result = await CreateStore().LoadLatestAsync(TestContext.Current.CancellationToken);

        result.Value.ShouldNotBeNull();
        result.Value!.Draft.Release.ShouldBeNull();
        result.Value.Draft.Finish.ShouldBe(RunFinish.StopAtReview);
    }

    [Fact]
    public async Task LoadLatestAsync_ScheduleReleaseFinishWithoutAReleaseTime_IsTreatedAsNoSnapshot()
    {
        var store = CreateStore();
        await store.SaveAsync(CreateScheduledSnapshot(new DateTimeOffset(2020, 12, 10, 21, 30, 0, TimeSpan.Zero)), TestContext.Current.CancellationToken);
        var root = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(FilePath, TestContext.Current.CancellationToken))!;
        var data = root["data"]!.AsObject();
        foreach (var key in data.Select(p => p.Key).Where(k => k.Contains("release", StringComparison.OrdinalIgnoreCase) && !k.Contains("finish", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            data.Remove(key);
        }

        await File.WriteAllTextAsync(FilePath, root.ToJsonString(), TestContext.Current.CancellationToken);

        var result = await CreateStore().LoadLatestAsync(TestContext.Current.CancellationToken);

        result.Value.ShouldBeNull();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
