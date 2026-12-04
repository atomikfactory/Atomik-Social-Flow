using System.Text.RegularExpressions;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Parsing;

/// <summary>Parses the resumed-activity component out of <c>dumpsys activity activities</c> output
/// (preferring <c>topResumedActivity=</c>, falling back to <c>ResumedActivity:</c>), or out of
/// <c>dumpsys window</c> output (<c>mCurrentFocus=</c>) when neither is present.</summary>
internal static partial class CurrentActivityParser
{
    /// <summary>Parses <paramref name="dumpsysActivityOutput" /> (the output of
    /// <c>dumpsys activity activities</c>). Returns <see cref="AdbErrorCodes.ParseError" /> when no
    /// resumed-activity line is found; callers should then try <see cref="ParseWindowFocus" /> as a
    /// fallback.</summary>
    public static Result<string> ParseActivities(string dumpsysActivityOutput)
    {
        ArgumentNullException.ThrowIfNull(dumpsysActivityOutput);

        var match = TopResumedActivity().Match(dumpsysActivityOutput);
        if (!match.Success)
        {
            match = ResumedActivity().Match(dumpsysActivityOutput);
        }

        return match.Success
            ? match.Groups["component"].Value
            : new Error(AdbErrorCodes.ParseError, "No resumed activity found in 'dumpsys activity activities' output.");
    }

    /// <summary>Parses <paramref name="dumpsysWindowOutput" /> (the output of <c>dumpsys window</c>)
    /// for the focused window's component, as a fallback when <see cref="ParseActivities" /> fails.</summary>
    public static Result<string> ParseWindowFocus(string dumpsysWindowOutput)
    {
        ArgumentNullException.ThrowIfNull(dumpsysWindowOutput);

        var match = CurrentFocus().Match(dumpsysWindowOutput);
        return match.Success
            ? match.Groups["component"].Value
            : new Error(AdbErrorCodes.ParseError, "No focused window found in 'dumpsys window' output.");
    }

    [GeneratedRegex(@"topResumedActivity=ActivityRecord\{\S+ u\d+ (?<component>[\w.]+/[\w.$]+)")]
    private static partial Regex TopResumedActivity();

    [GeneratedRegex(@"ResumedActivity:\s*ActivityRecord\{\S+ u\d+ (?<component>[\w.]+/[\w.$]+)")]
    private static partial Regex ResumedActivity();

    [GeneratedRegex(@"mCurrentFocus=Window\{\S+ u\d+ (?<component>[\w.]+/[\w.$]+)\}")]
    private static partial Regex CurrentFocus();
}
