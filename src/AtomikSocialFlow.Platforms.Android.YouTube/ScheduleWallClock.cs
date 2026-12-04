using System.Globalization;
using System.Text.RegularExpressions;

namespace AtomikSocialFlow.Platforms.Android.YouTube;

/// <summary>Reads and writes the date and time texts of YouTube's schedule controls (docs/plan/12 S35-S39): the date field's
/// content-desc ("Dec 10, 2026, 9:30 p.m." with a narrow no-break space U+202F before the marker, or "Dec 10, 2026, 21:30" on a
/// 24-hour phone) and the stock date picker's day cells ("10 December 2026"). English month names only; anything else does not
/// parse, which the caller treats as "cannot verify" and so never taps the final control.</summary>
internal static class ScheduleWallClock
{
    private static readonly Regex _fieldText = new(
        @"^\s*(?<month>[A-Za-z]{3,9})\.?\s+(?<day>\d{1,2}),\s*(?<year>\d{4}),?\s+(?<hour>\d{1,2}):(?<minute>\d{2})\s*(?<marker>[AaPp]\s?\.?\s?[Mm]\.?)?\s*$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _dayCell = new(
        @"^(?<day>\d{1,2}) (?<month>[A-Za-z]+) (?<year>\d{4})$",
        RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture,
        TimeSpan.FromSeconds(1));

    /// <summary>Parses the date field's value. <paramref name="usesTwelveHourClock" /> reports whether an a.m./p.m. marker was present.</summary>
    public static bool TryParseFieldText(string? text, out DateTime wallClock, out bool usesTwelveHourClock)
    {
        wallClock = default;
        usesTwelveHourClock = false;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = _fieldText.Match(Normalize(text));
        if (!match.Success || !TryParseMonth(match.Groups["month"].Value, out var month))
        {
            return false;
        }

        var year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(match.Groups["day"].Value, CultureInfo.InvariantCulture);
        var hour = int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture);
        var minute = int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture);
        if (year is < 2000 or > 2100 || day < 1 || day > DateTime.DaysInMonth(year, month) || minute > 59)
        {
            return false;
        }

        var marker = match.Groups["marker"];
        if (marker.Success)
        {
            if (hour is < 1 or > 12)
            {
                return false;
            }

            var pm = char.ToUpperInvariant(marker.Value[0]) == 'P';
            hour = (hour % 12) + (pm ? 12 : 0);
            usesTwelveHourClock = true;
        }
        else if (hour > 23)
        {
            return false;
        }

        wallClock = new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Unspecified);
        return true;
    }

    /// <summary>The content-desc of the date picker's cell for <paramref name="date" />, e.g. <c>"04 December 2026"</c>.</summary>
    public static string DayCellDescription(DateTime date) => date.ToString("dd MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>Reads the (year, month) a date-picker day cell belongs to; false for any other text.</summary>
    public static bool TryParseDayCell(string? description, out int year, out int month)
    {
        year = 0;
        month = 0;
        if (string.IsNullOrEmpty(description))
        {
            return false;
        }

        var match = _dayCell.Match(description);
        if (!match.Success || !TryParseMonth(match.Groups["month"].Value, out month))
        {
            return false;
        }

        year = int.Parse(match.Groups["year"].Value, CultureInfo.InvariantCulture);
        return true;
    }

    /// <summary>The 12-hour clock hour (1-12) for a 24-hour <paramref name="hour" />.</summary>
    public static int TwelveHour(int hour) => hour % 12 == 0 ? 12 : hour % 12;

    /// <summary>Reduces an a.m./p.m. label ("a.m.", "A.M.", "PM") to "am" or "pm"; null for anything else.</summary>
    public static string? NormalizeMarker(string? label)
    {
        if (label is null)
        {
            return null;
        }

        var reduced = new string(Normalize(label).Where(char.IsLetter).ToArray()).ToLowerInvariant();
        return reduced is "am" or "pm" ? reduced : null;
    }

    private static string Normalize(string text) => text.Replace('\u202f', ' ').Replace('\u00a0', ' ').Replace('\u2009', ' ');

    private static bool TryParseMonth(string name, out int month)
    {
        month = 0;
        if (!DateTime.TryParseExact(name, ["MMMM", "MMM"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        month = parsed.Month;
        return true;
    }
}
