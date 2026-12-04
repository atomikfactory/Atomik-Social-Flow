using System.Globalization;
using System.Text.RegularExpressions;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>Pure builders for the <c>content</c> shell commands used to register a pushed video with
/// MediaStore and look up its id, plus the row parser for <c>content query</c> output
/// (<c>Row: 0 _id=123, _display_name=foo.mp4, _size=456</c>).</summary>
internal static partial class MediaStoreCommands
{
    /// <summary>Builds <c>content call --uri content://media/external/file --method scan_file --arg &lt;absolutePath&gt;</c>,
    /// which makes MediaStore aware of a file pushed outside of it. <paramref name="absolutePath" /> must be the
    /// <c>/storage/emulated/0/...</c> form (<c>/sdcard</c> is a symlink MediaStore does not resolve).</summary>
    public static ShellCommand BuildScanFileCommand(string absolutePath) =>
        ShellCommand.FromArguments("content", "call", "--uri", "content://media/external/file", "--method", "scan_file", "--arg", absolutePath);

    /// <summary>Builds a <c>content query</c> for the video with <paramref name="displayName" /> under
    /// <paramref name="relativePath" /> (MediaStore's <c>relative_path</c>, e.g. <c>Movies/AtomikSocialFlow/</c>).</summary>
    public static ShellCommand BuildQueryCommand(string relativePath, string displayName) =>
        ShellCommand.FromArguments(
            "content", "query",
            "--uri", "content://media/external/video/media",
            "--projection", "_id:_display_name:_size",
            "--where", string.Create(CultureInfo.InvariantCulture, $"relative_path='{relativePath}' AND _display_name='{displayName}'"));

    /// <summary>Builds a <c>content delete</c> for the video row with <paramref name="displayName" /> under
    /// <paramref name="relativePath" />. Callers must pass a name already validated as quote-free.</summary>
    public static ShellCommand BuildDeleteCommand(string relativePath, string displayName) =>
        ShellCommand.FromArguments(
            "content", "delete",
            "--uri", "content://media/external/video/media",
            "--where", string.Create(CultureInfo.InvariantCulture, $"relative_path='{relativePath}' AND _display_name='{displayName}'"));

    /// <summary>One row of a <c>content query</c> result.</summary>
    public readonly record struct Row(string Id, string DisplayName, long SizeBytes);

    /// <summary>Parses every <c>Row: N _id=..., _display_name=..., _size=...</c> line.</summary>
    public static IReadOnlyList<Row> ParseRows(string output)
    {
        ArgumentNullException.ThrowIfNull(output);

        var rows = new List<Row>();
        foreach (Match match in RowPattern().Matches(output))
        {
            var sizeText = match.Groups["size"].Value;
            var size = long.TryParse(sizeText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0L;
            rows.Add(new Row(match.Groups["id"].Value, match.Groups["name"].Value, size));
        }

        return rows;
    }

    [GeneratedRegex(@"Row:\s*\d+\s+_id=(?<id>\d+),\s*_display_name=(?<name>[^,]*),\s*_size=(?<size>\d+)")]
    private static partial Regex RowPattern();
}
