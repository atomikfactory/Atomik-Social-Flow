using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>The input to a "prepare for several platforms in one push" batch run (docs/plan/09 §0
/// decision 4, §5.1, §5.2): the device to run against and one <see cref="ShortDraft" /> per selected
/// platform, in the user's chosen order. Each draft already carries its own platform, metadata shaped
/// for that platform and the shared music/audio mix. Finishes may be mixed (docs/plan/12, FR-20): a YouTube draft
/// built with <c>RunFinish.ScheduleRelease</c> and its <c>ReleaseSchedule</c> is scheduled by the engine and the batch
/// moves on (<see cref="BatchPlatformOutcome.ReleaseScheduled" />), while the other drafts keep the finish the
/// user chose (<c>StopAtReview</c> pauses for the user, <c>SaveDraft</c> saves and moves on). Each draft's finish is
/// validated by <c>ShortDraft.Create</c>; the batch never turns one platform's finish into another's.</summary>
public sealed record PrepareBatchRequest(string DeviceSerial, IReadOnlyList<ShortDraft> Drafts);
