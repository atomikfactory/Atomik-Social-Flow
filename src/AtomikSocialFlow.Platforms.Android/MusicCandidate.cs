namespace AtomikSocialFlow.Platforms.Android;

/// <summary>One row offered by a platform's native music picker after a search, reduced to the
/// fields a matcher needs. <see cref="Label" /> is the original row label (e.g. the row's
/// accessibility content description), kept for diagnostics and for reporting candidates back to
/// the user when nothing matched confidently.</summary>
public sealed record MusicCandidate(string Label, string Title, string Channel);
