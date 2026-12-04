using System.Globalization;
using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Infrastructure.Adb.Parsing;

/// <summary>Parses the lines <c>adb push -p</c> writes to stdout: repeated progress lines
/// (<c>[ 45%] /remote/path</c>, separated by carriage returns) and a final summary line
/// (<c>1 file pushed, 0 skipped. 28.1 MB/s (5250019 bytes in 0.178s)</c>).</summary>
internal static partial class PushProgressParser
{
    /// <summary>The final byte count and duration reported by adb once a push completes.</summary>
    public readonly record struct Summary(long BytesTransferred, double Seconds);

    /// <summary>Parses a progress line into a percentage (0-100), or null when <paramref name="line" />
    /// is not a progress line.</summary>
    public static int? TryParseProgressPercent(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var match = ProgressLine().Match(line);
        return match.Success ? int.Parse(match.Groups["percent"].Value, CultureInfo.InvariantCulture) : null;
    }

    /// <summary>Parses the final "N file(s) pushed..." summary line, or null when <paramref name="line" />
    /// is not that line.</summary>
    public static Summary? TryParseSummary(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var match = SummaryLine().Match(line);
        if (!match.Success)
        {
            return null;
        }

        var bytes = long.Parse(match.Groups["bytes"].Value, CultureInfo.InvariantCulture);
        var seconds = double.Parse(match.Groups["seconds"].Value, CultureInfo.InvariantCulture);
        return new Summary(bytes, seconds);
    }

    [GeneratedRegex(@"^\[\s*(?<percent>\d{1,3})%\]\s*\S*$")]
    private static partial Regex ProgressLine();

    [GeneratedRegex(@"\d+\s+files?\s+pushed.*?\((?<bytes>\d+)\s+bytes\s+in\s+(?<seconds>[\d.]+)s\)")]
    private static partial Regex SummaryLine();
}
