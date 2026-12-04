using System.Globalization;
using System.Text;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.Instagram;

/// <summary>
/// Matches a catalog <see cref="MusicTrack" /> against Instagram audio-picker candidates
/// (<see cref="InstagramTrackRow" />). Reuses YouTube's normalise-and-score approach
/// (<c>YouTubeMusicMatcher</c>, docs/adding-a-platform.md §5): normalizes both sides (lower-case,
/// diacritics stripped, punctuation collapsed, a handful of noise phrases removed), then scores as
/// a weighted token overlap — half for how much of the track's title is covered by the candidate's
/// title, half for how much of the track's artist is covered by the candidate's artist (a track's
/// Artist and Aliases are both tried; whichever covers more wins).
/// </summary>
public sealed class InstagramMusicMatcher : IMusicMatcher
{
    private const double SelectThreshold = 0.85;
    private const double AmbiguityMargin = 0.05;
    private const int MaxReportedCandidates = 5;

    /// <summary>Tokens dropped after normalization: common decoration that carries no matching
    /// signal (e.g. "Song Title (Official Video) [HD]").</summary>
    private static readonly HashSet<string> _noiseTokens = new(StringComparer.Ordinal)
    {
        "official", "video", "audio", "lyrics", "lyric", "hd",
    };

    /// <inheritdoc />
    public MatchResult Match(MusicTrack track, IReadOnlyList<MusicCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(candidates);

        if (candidates.Count == 0)
        {
            return new MatchResult.NotFound([]);
        }

        var titleQueries = new[] { track.Title }.Concat(track.Aliases).Select(Normalize).ToList();
        var artistQueries = new[] { track.Artist }.Concat(track.Aliases).Select(Normalize).ToList();

        var scored = candidates
            .Select(candidate => (Candidate: candidate, Score: Score(titleQueries, artistQueries, candidate)))
            .OrderByDescending(x => x.Score)
            .ToList();

        var top = scored[0];
        if (top.Score < SelectThreshold)
        {
            return new MatchResult.NotFound(scored.Take(MaxReportedCandidates).Select(x => x.Candidate).ToList());
        }

        var withinMargin = scored.Where(x => x.Score >= SelectThreshold && top.Score - x.Score <= AmbiguityMargin).ToList();
        if (withinMargin.Count > 1)
        {
            return new MatchResult.Ambiguous(withinMargin.Select(x => x.Candidate).ToList());
        }

        return new MatchResult.Selected(top.Candidate, top.Score);
    }

    private static double Score(List<string> titleQueries, List<string> artistQueries, MusicCandidate candidate)
    {
        var candidateTitleTokens = Tokenize(Normalize(candidate.Title));
        var candidateArtistTokens = Tokenize(Normalize(candidate.Channel));

        var titleScore = titleQueries.Max(query => Overlap(Tokenize(query), candidateTitleTokens));
        var artistScoreViaArtist = artistQueries.Max(query => Overlap(Tokenize(query), candidateArtistTokens));
        var artistScoreViaTitle = artistQueries.Max(query => Overlap(Tokenize(query), candidateTitleTokens));
        var artistScore = Math.Max(artistScoreViaArtist, artistScoreViaTitle);

        return (0.5 * titleScore) + (0.5 * artistScore);
    }

    /// <summary>The fraction of <paramref name="queryTokens" /> that also appear in
    /// <paramref name="candidateTokens" /> (recall against the query side, so extra words on the
    /// candidate side never penalize a match).</summary>
    private static double Overlap(List<string> queryTokens, List<string> candidateTokens)
    {
        if (queryTokens.Count == 0)
        {
            return 0;
        }

        var candidateSet = candidateTokens.ToHashSet(StringComparer.Ordinal);
        var matched = queryTokens.Count(t => candidateSet.Contains(t));
        return (double)matched / queryTokens.Count;
    }

    private static List<string> Tokenize(string normalized) =>
        normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(token => !_noiseTokens.Contains(token)).ToList();

    /// <summary>Lower-cases, strips diacritics (Unicode NFD, drop non-spacing marks), and collapses
    /// everything that isn't a letter/digit to spaces. Noise-token removal happens in <see cref="Tokenize" />.</summary>
    private static string Normalize(string value)
    {
        var decomposed = value.Normalize(NormalizationForm.FormD);
        var withoutMarks = new StringBuilder(decomposed.Length);
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                withoutMarks.Append(ch);
            }
        }

        var lower = withoutMarks.ToString().Normalize(NormalizationForm.FormC).ToLowerInvariant();

        var cleaned = new StringBuilder(lower.Length);
        foreach (var ch in lower)
        {
            cleaned.Append(char.IsLetterOrDigit(ch) ? ch : ' ');
        }

        return cleaned.ToString();
    }
}
