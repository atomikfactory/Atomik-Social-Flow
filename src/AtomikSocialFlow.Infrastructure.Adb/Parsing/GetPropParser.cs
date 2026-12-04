using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Infrastructure.Adb.Parsing;

/// <summary>Parses the output of <c>adb shell getprop</c> (lines of the form <c>[key]: [value]</c>).</summary>
internal static partial class GetPropParser
{
    /// <summary>Parses every <c>[key]: [value]</c> line in <paramref name="output" /> into a dictionary.
    /// Unparsable lines are ignored.</summary>
    public static IReadOnlyDictionary<string, string> Parse(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in PropertyLine().Matches(output))
        {
            result[match.Groups["key"].Value] = match.Groups["value"].Value;
        }

        return result;
    }

    [GeneratedRegex(@"^\[(?<key>[^\]]+)\]:\s*\[(?<value>[^\]]*)\]\s*$", RegexOptions.Multiline)]
    private static partial Regex PropertyLine();
}
