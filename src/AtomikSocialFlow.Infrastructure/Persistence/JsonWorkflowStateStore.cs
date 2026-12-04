using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>
/// The persisted shape of a workflow snapshot. <see cref="ShortDraft" /> and
/// <see cref="PublishMetadata" /> only expose validating factories (no public constructor), so the
/// draft is flattened here and rebuilt through those factories on load, using a permissive
/// <see cref="PlatformCapabilities" /> reconstructed just for that purpose (the platform/music-support
/// flag are the only checks <see cref="ShortDraft.Create" /> performs).
/// </summary>
internal sealed record WorkflowSnapshotData(
    Guid RunId,
    WorkflowState State,
    WorkflowStatus Status,
    Platform Platform,
    VideoAsset Video,
    MusicTrack? MusicTrack,
    MusicSelectionMode? MusicMode,
    string? MusicQuery,
    AudioMix AudioMix,
    string MetadataTitle,
    string MetadataDescription,
    string DeviceSerial,
    DeviceVideoReference? DeviceVideo,
    ManualActionRequest? PendingAction,
    DateTimeOffset UpdatedAt,
    RunFinish Finish = RunFinish.StopAtReview,
    DateTimeOffset? ReleaseAt = null);

/// <summary>A <see cref="IWorkflowStateStore" /> backed by a single JSON file
/// (<c>state\workflow.json</c>) holding only the latest snapshot.</summary>
public sealed class JsonWorkflowStateStore : IWorkflowStateStore
{
    private static readonly VideoConstraints _permissiveVideoConstraints = new(
        ["mp4", "mov", "webm", "3gp", "mkv"], TimeSpan.MaxValue, long.MaxValue, 0, AspectRatio.FromDimensions(9, 16), false);

    private readonly JsonFileStore<WorkflowSnapshotData?> _store;
    private readonly ILogger<JsonWorkflowStateStore> _logger;

    /// <summary>Creates a store backed by <paramref name="filePath" />.</summary>
    public JsonWorkflowStateStore(string filePath, IClock clock, ILogger<JsonWorkflowStateStore> logger)
    {
        _logger = logger;
        _store = new JsonFileStore<WorkflowSnapshotData?>(filePath, clock, logger, new JsonFileStoreOptions<WorkflowSnapshotData?>
        {
            CurrentSchemaVersion = 1,
            DefaultFactory = () => null,
        });
    }

    /// <inheritdoc />
    public async Task<Result> SaveAsync(WorkflowSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var data = new WorkflowSnapshotData(
            snapshot.RunId,
            snapshot.State,
            snapshot.Status,
            snapshot.Draft.Platform,
            snapshot.Draft.Video,
            snapshot.Draft.Music?.Track,
            snapshot.Draft.Music?.Mode,
            snapshot.Draft.Music?.Query,
            snapshot.Draft.AudioMix,
            snapshot.Draft.Metadata.Title,
            snapshot.Draft.Metadata.Description,
            snapshot.DeviceSerial,
            snapshot.DeviceVideo,
            snapshot.PendingAction,
            snapshot.UpdatedAt,
            snapshot.Draft.Finish,
            snapshot.Draft.Release?.PublishAt);

        try
        {
            await _store.SaveAsync(data, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (IOException ex)
        {
            return new Error("WorkflowState.SaveFailed", ex.Message);
        }
    }

    /// <inheritdoc />
    public async Task<Result<WorkflowSnapshot?>> LoadLatestAsync(CancellationToken cancellationToken)
    {
        var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (data is null)
        {
            return Result<WorkflowSnapshot?>.Success(null);
        }

        var snapshot = ToSnapshot(data);
        if (snapshot is null)
        {
            _logger.LogWarning("Persisted workflow snapshot could not be reconstructed; treating as no snapshot.");
            return Result<WorkflowSnapshot?>.Success(null);
        }

        return Result<WorkflowSnapshot?>.Success(snapshot);
    }

    /// <inheritdoc />
    public async Task<Result> ClearAsync(Guid runId, CancellationToken cancellationToken)
    {
        var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (data is not null && data.RunId == runId)
        {
            _store.Delete();
        }

        return Result.Success();
    }

    private static WorkflowSnapshot? ToSnapshot(WorkflowSnapshotData data)
    {
        var capabilities = new PlatformCapabilities(
            data.Platform,
            data.MusicTrack is not null,
            SupportsAudioMixing: true,
            SupportsTitle: true,
            SupportsDescription: true,
            SupportsDrafts: true,
            SupportsManualReview: true,
            TitleMaxLength: int.MaxValue,
            DescriptionMaxLength: int.MaxValue,
            VideoConstraints: _permissiveVideoConstraints,
            SupportsScheduledRelease: true);

        // Snapshots saved before FR-20 have no ReleaseAt (null) and a Finish that is never ScheduleRelease. A saved schedule
        // is restored as it was, not re-judged against today's clock: ReleaseSchedule.Create only accepts an instant at
        // least MinimumLeadTime after "now", so it is given a "now" exactly that far before the saved instant. The
        // engine re-checks the real clock right before any tap (ScheduleReleaseStep), so nothing here can cause one.
        ReleaseSchedule? release = null;
        if (data.ReleaseAt is { } releaseAt)
        {
            var restored = ReleaseSchedule.Create(releaseAt, releaseAt - ReleaseSchedule.MinimumLeadTime);
            if (restored.IsFailure)
            {
                return null;
            }

            release = restored.Value;
        }

        var metadataResult = PublishMetadata.Create(data.MetadataTitle, data.MetadataDescription, capabilities);
        if (metadataResult.IsFailure)
        {
            return null;
        }

        MusicSelection? music = data.MusicTrack is not null
            ? MusicSelection.Create(data.MusicTrack, data.MusicMode ?? MusicSelectionMode.Automatic, data.MusicQuery)
            : null;

        var draftResult = ShortDraft.Create(data.Platform, data.Video, music, data.AudioMix, metadataResult.Value, capabilities, data.Finish, release);
        if (draftResult.IsFailure)
        {
            return null;
        }

        return new WorkflowSnapshot(
            data.RunId, data.State, data.Status, draftResult.Value, data.DeviceSerial, data.DeviceVideo, data.PendingAction, data.UpdatedAt);
    }
}
