using System.Text;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>
/// Encodes text for <c>adb shell input text &lt;encoded&gt;</c>: a literal space becomes the two
/// characters <c>%s</c> (Android's own <c>input text</c> convention — general <c>%XX</c> sequences are
/// <em>not</em> decoded, they are typed literally), and every device-shell metacharacter is escaped with
/// a leading backslash so the whole result can be sent as one unquoted shell word. Text is split on
/// <c>\n</c> so the caller can send <see cref="AndroidKey.Enter" /> between lines, and each line is
/// chunked into segments of at most <see cref="MaxChunkLength" /> source characters. Non-ASCII input is
/// rejected (returns <see cref="AdbErrorCodes.UnsupportedText" />); <see cref="AdbClient" />'s
/// <c>SendTextAsync</c> treats that as "route through the clipboard-paste helper instead" rather than a
/// dead end, and normalizes "\r\n"/a lone "\r" to "\n" before calling this, so its callers never see
/// this error for a CR-only line break, only for characters neither path can deliver.
/// </summary>
internal static class AdbTextEscaper
{
    /// <summary>The maximum number of source characters sent per <c>input text</c> invocation.</summary>
    public const int MaxChunkLength = 200;

    private static readonly char[] _shellSpecialCharacters =
        ['\'', '"', '\\', '$', '`', '&', ';', '|', '<', '>', '(', ')', '*', '?', '[', ']', '#', '~', '!', '%'];

    /// <summary>
    /// Splits <paramref name="text" /> into lines, each chunked into encoded <c>input text</c> segments
    /// ready to send verbatim (unquoted) after <c>input text</c>. The outer list has one entry per line
    /// (send <see cref="AndroidKey.Enter" /> between them); a blank line yields an empty inner list.
    /// </summary>
    public static Result<IReadOnlyList<IReadOnlyList<string>>> Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        foreach (var character in text)
        {
            if (character is '\n')
            {
                continue;
            }

            if (character is < (char)0x20 or > (char)0x7E)
            {
                return new Error(
                    AdbErrorCodes.UnsupportedText,
                    $"Text contains a character (U+{(int)character:X4}) that 'input text' cannot deliver reliably.");
            }
        }

        var lines = text.Split('\n');
        var result = new List<IReadOnlyList<string>>(lines.Length);
        foreach (var line in lines)
        {
            result.Add(ChunkLine(line));
        }

        return Result<IReadOnlyList<IReadOnlyList<string>>>.Success(result);
    }

    /// <summary>Reverses <see cref="EncodeSegment" /> (used by tests to prove the encoding round-trips).</summary>
    internal static string Unescape(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);

        var builder = new StringBuilder(encoded.Length);
        var i = 0;
        while (i < encoded.Length)
        {
            if (encoded[i] == '%' && i + 1 < encoded.Length && encoded[i + 1] == 's')
            {
                builder.Append(' ');
                i += 2;
            }
            else if (encoded[i] == '\\' && i + 1 < encoded.Length)
            {
                builder.Append(encoded[i + 1]);
                i += 2;
            }
            else
            {
                builder.Append(encoded[i]);
                i++;
            }
        }

        return builder.ToString();
    }

    private static List<string> ChunkLine(string line)
    {
        if (line.Length == 0)
        {
            return [];
        }

        var chunks = new List<string>();
        for (var offset = 0; offset < line.Length; offset += MaxChunkLength)
        {
            var length = Math.Min(MaxChunkLength, line.Length - offset);
            chunks.Add(EncodeSegment(line.Substring(offset, length)));
        }

        return chunks;
    }

    private static string EncodeSegment(string segment)
    {
        var builder = new StringBuilder(segment.Length * 2);
        foreach (var character in segment)
        {
            if (character == ' ')
            {
                builder.Append("%s");
            }
            else if (Array.IndexOf(_shellSpecialCharacters, character) >= 0)
            {
                builder.Append('\\').Append(character);
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }
}
