using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>A single progress notification raised by <see cref="PrepareBatchWorkflow" />: which
/// platform it concerns, that platform's position in the batch, and the batch's status at that
/// moment. Raised once with <c>Message == "Started"</c> right before a platform's run begins, once
/// more with its outcome ("ReadyForReview", "DraftSaved", "ReleaseScheduled", "Paused", "Failed", "Skipped", or
/// "Cancelled"), and finally with <c>Message == "Completed"</c> once every platform has been
/// processed (using the last platform in the batch and <c>Index == Count</c>).</summary>
public sealed record BatchProgress(Platform Platform, int Index, int Count, string Message, BatchStatus Status);
