namespace AtomikSocialFlow.Platforms.Android;

/// <summary>The result of matching a catalog <c>MusicTrack</c> against the candidates a native music
/// picker returned for a search.</summary>
public abstract record MatchResult
{
    private MatchResult()
    {
    }

    /// <summary>Exactly one candidate scored at or above the matcher's confidence threshold.</summary>
    public sealed record Selected(MusicCandidate Candidate, double Score) : MatchResult;

    /// <summary>Two or more candidates scored above the threshold within a small margin of each other.</summary>
    public sealed record Ambiguous(IReadOnlyList<MusicCandidate> Candidates) : MatchResult;

    /// <summary>No candidate scored at or above the threshold.</summary>
    public sealed record NotFound(IReadOnlyList<MusicCandidate> Candidates) : MatchResult;
}
