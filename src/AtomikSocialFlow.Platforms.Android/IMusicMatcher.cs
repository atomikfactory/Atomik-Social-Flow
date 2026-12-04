using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android;

/// <summary>Pure, testable matching of a catalog track against a native music picker's search
/// results. Platform-neutral: parsing a platform's row format into <see cref="MusicCandidate" /> is
/// the platform automation's job (e.g. <c>YouTubeMusicMatcher</c> parses YouTube's row content
/// descriptions before calling this).</summary>
public interface IMusicMatcher
{
    /// <summary>Scores <paramref name="candidates" /> against <paramref name="track" /> and returns
    /// the outcome.</summary>
    MatchResult Match(MusicTrack track, IReadOnlyList<MusicCandidate> candidates);
}
