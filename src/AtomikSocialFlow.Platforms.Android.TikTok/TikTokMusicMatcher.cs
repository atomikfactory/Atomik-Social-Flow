using System.Globalization;
using System.Text;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.TikTok;

/// <summary>
/// Matches a catalog <see cref="MusicTrack" /> against TikTok sound-sheet-row candidates (and, since
/// docs/tiktok-automation.md's OCR search fallback, against candidates OCR'd from TikTok's search
/// results too — see <see cref="TikTokSoundSearchResultRow" />) (docs/adding-a-platform.md §5: reuse
/// YouTube's normalize-and-score approach rather than reinventing matching). Normalizes both sides
/// (lower-case, diacritics stripped, punctuation collapsed, a handful of noise phrases removed), then
/// scores as a weighted token-overlap: half for how much of the track's title is covered by the
/// candidate's title, half for how much of the track's artist is covered by the candidate's artist (a
/// track's Artist and Aliases are both tried; whichever covers more wins). The title half also credits
/// a full match when the candidate is a genuine truncated prefix of the query (<see cref="IsTruncatedPrefixOf" />)
/// — TikTok's UI, and so the OCR reading it, cuts a long title short with an ellipsis mid-word.
/// </summary>
public sealed class TikTokMusicMatcher : IMusicMatcher
{
    private const double SelectThreshold = 0.85;
    private const double AmbiguityMargin = 0.05;
    private const int MaxReportedCandidates = 5;

    /// <summary>Tokens dropped after normalization: common decoration that carries no matching signal.</summary>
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

        var titleScore = titleQueries.Max(query => TitleOverlap(Tokenize(query), candidateTitleTokens));
        var artistScoreViaArtist = artistQueries.Max(query => Overlap(Tokenize(query), candidateArtistTokens));
        var artistScoreViaTitle = artistQueries.Max(query => Overlap(Tokenize(query), candidateTitleTokens));
        var artistScore = Math.Max(artistScoreViaArtist, artistScoreViaTitle);

        return (0.5 * titleScore) + (0.5 * artistScore);
    }

    /// <summary>Title-only overlap: a full-credit match (score 1.0) when <paramref name="candidateTokens" />
    /// is a genuine truncated prefix of <paramref name="queryTokens" /> (see
    /// <see cref="IsTruncatedPrefixOf" />) — TikTok's OCR'd search-result rows cut a long title short
    /// with an ellipsis mid-word (docs/tiktok-automation.md's OCR search fallback,
    /// <see cref="TikTokSoundSearchResultRow" />), which the plain token-recall <see cref="Overlap" />
    /// would otherwise score below the selection threshold on the truncated word alone — falling back
    /// to that same recall scoring otherwise.</summary>
    private static double TitleOverlap(List<string> queryTokens, List<string> candidateTokens) =>
        IsTruncatedPrefixOf(candidateTokens, queryTokens) ? 1.0 : Overlap(queryTokens, candidateTokens);

    /// <summary>True when <paramref name="candidateTokens" /> equals <paramref name="queryTokens" />'s
    /// first N tokens exactly, except that the candidate's very last token only needs to be a
    /// non-empty prefix of the query's corresponding (Nth) token rather than equal to it — the one
    /// place TikTok's UI (and so the OCR reading it) ever truncates a title, e.g. candidate tokens
    /// <c>[godzilla, appears, terror, of, m]</c> against query tokens
    /// <c>[godzilla, appears, terror, of, mechagodzilla]</c>. Every earlier token must match exactly,
    /// so this never lets an unrelated short word coincidentally "prefix-match" elsewhere in the title.</summary>
    private static bool IsTruncatedPrefixOf(List<string> candidateTokens, List<string> queryTokens)
    {
        if (candidateTokens.Count == 0 || candidateTokens.Count > queryTokens.Count)
        {
            return false;
        }

        for (var i = 0; i < candidateTokens.Count - 1; i++)
        {
            if (!string.Equals(candidateTokens[i], queryTokens[i], StringComparison.Ordinal))
            {
                return false;
            }
        }

        var lastCandidateToken = candidateTokens[^1];
        var correspondingQueryToken = queryTokens[candidateTokens.Count - 1];
        return lastCandidateToken.Length > 0 && correspondingQueryToken.StartsWith(lastCandidateToken, StringComparison.Ordinal);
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
