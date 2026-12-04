using System.Buffers;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>
/// Renders a <see cref="ShellCommand" />'s raw argument tokens into the tokens actually handed to
/// <c>adb -s &lt;serial&gt; shell ...</c>. <c>adb shell</c> joins its trailing arguments with a single
/// space and sends that one string to the device's POSIX shell, so any token containing whitespace or
/// a shell metacharacter is wrapped in single quotes here (embedded single quotes become
/// <c>'\''</c>) — never by concatenating a command line ourselves. Single quotes preserve every
/// character literally, including <c>$</c>, so a component name such as
/// <c>com.google.android.youtube/.app.honeycomb.Shell$HomeActivity</c> survives unescaped.
/// </summary>
internal static class ShellCommandRenderer
{
    private static readonly SearchValues<char> _specialCharacters =
        SearchValues.Create(" '\"\\$`&;|<>()*?[]#~!%");

    /// <summary>Quotes a single token for the device shell, leaving it bare when it contains no
    /// characters that require quoting.</summary>
    public static string QuoteToken(string token)
    {
        ArgumentNullException.ThrowIfNull(token);

        if (token.Length == 0)
        {
            return "''";
        }

        return token.AsSpan().IndexOfAny(_specialCharacters) < 0
            ? token
            : "'" + token.Replace("'", "'\\''", StringComparison.Ordinal) + "'";
    }

    /// <summary>Renders every argument of <paramref name="command" />, quoted as needed. Each element of
    /// the result is one token to pass to <c>adb.exe</c>'s <see cref="System.Diagnostics.ProcessStartInfo.ArgumentList" />
    /// after <c>-s &lt;serial&gt; shell</c>.</summary>
    public static IReadOnlyList<string> RenderArguments(ShellCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return [.. command.Arguments.Select(QuoteToken)];
    }

    /// <summary>The full device-shell command line, as adb would join it (for diagnostics/logging only;
    /// never re-parsed).</summary>
    public static string RenderCommandLine(ShellCommand command) => string.Join(' ', RenderArguments(command));
}
