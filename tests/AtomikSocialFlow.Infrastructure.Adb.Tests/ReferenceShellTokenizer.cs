using System.Text;

namespace AtomikSocialFlow.Infrastructure.Adb.Tests;

/// <summary>
/// A minimal, independent tokenizer used only to prove <c>ShellCommandRenderer</c> round-trips: splits
/// a rendered command line back into tokens, understanding exactly the quoting style the renderer
/// produces (a token is either bare, with no spaces or quotes, or fully wrapped in <c>'...'</c> with
/// embedded quotes written as <c>'\''</c>). This intentionally does not implement general POSIX shell
/// grammar (no double quotes, backslash escapes outside of quotes, globbing, etc.) — it only needs to
/// reverse what the renderer under test emits.
/// </summary>
internal static class ReferenceShellTokenizer
{
    public static IReadOnlyList<string> Tokenize(string commandLine)
    {
        ArgumentNullException.ThrowIfNull(commandLine);

        var tokens = new List<string>();
        var i = 0;
        var n = commandLine.Length;

        while (i < n)
        {
            while (i < n && commandLine[i] == ' ')
            {
                i++;
            }

            if (i >= n)
            {
                break;
            }

            if (commandLine[i] == '\'')
            {
                tokens.Add(ReadQuotedToken(commandLine, ref i));
            }
            else
            {
                var start = i;
                while (i < n && commandLine[i] != ' ')
                {
                    i++;
                }

                tokens.Add(commandLine[start..i]);
            }
        }

        return tokens;
    }

    private static string ReadQuotedToken(string commandLine, ref int i)
    {
        i++; // consume the opening quote
        var start = i;
        var builder = new StringBuilder();

        while (true)
        {
            var nextQuote = commandLine.IndexOf('\'', i);
            if (nextQuote < 0)
            {
                throw new FormatException($"Unterminated quoted token starting at index {start} in '{commandLine}'.");
            }

            var isEscapedEmbeddedQuote = nextQuote + 1 < commandLine.Length && commandLine[nextQuote + 1] == '\\';
            if (!isEscapedEmbeddedQuote)
            {
                builder.Append(commandLine, i, nextQuote - i);
                i = nextQuote + 1; // consume the closing quote
                return builder.ToString();
            }

            // The 4-character sequence '\'' represents one literal embedded quote.
            builder.Append(commandLine, i, nextQuote - i).Append('\'');
            i = nextQuote + 4;
        }
    }
}
