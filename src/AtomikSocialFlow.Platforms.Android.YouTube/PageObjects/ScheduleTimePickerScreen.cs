using System.Globalization;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Platforms.Android.Selectors;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The stock Android time-picker dialog (docs/plan/12 S37/S38). It opens in clock mode, which cannot be driven reliably, so the
/// automation switches to text mode and types the time. Opening the keyboard moves the whole dialog up (~410 px), so every
/// control is re-resolved from a fresh dump right before it is tapped. A phone in 24-hour format has no a.m./p.m. spinner.</summary>
internal sealed class ScheduleTimePickerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the clock-mode dialog's "Switch to text input mode" toggle.</summary>
    public Task<Result> SwitchToTextModeAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.ScheduleTimeSwitchToText, cancellationToken);

    /// <summary>Taps OK.</summary>
    public Task<Result> TapOkAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.ScheduleDialogOk, cancellationToken);

    /// <summary>Best-effort CANCEL of whatever stock dialog is open (leaves the previous value untouched); failures are ignored.</summary>
    public async Task CancelAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _ui.TapAsync(YouTubeSelectors.ScheduleDialogCancel, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Nothing sensible to do: the caller is already abandoning the schedule.
        }
    }

    /// <summary>Types <paramref name="time" /> into the text-mode dialog (without confirming it) and checks the dialog shows it.</summary>
    public async Task<Result> EnterAsync(DateTime time, CancellationToken cancellationToken)
    {
        var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return dump.ToResult();
        }

        var twelveHour = SelectorResolver.Resolve(_ui.Catalog.GetSelector(YouTubeSelectors.ScheduleTimeAmPmSpinner), dump.Value) is not null;
        var hourText = (twelveHour ? ScheduleWallClock.TwelveHour(time.Hour) : time.Hour).ToString(CultureInfo.InvariantCulture);
        var minuteText = time.Minute.ToString("D2", CultureInfo.InvariantCulture);

        var typeHour = await TypeIntoFieldAsync(YouTubeSelectors.ScheduleTimeInputHour, hourText, cancellationToken).ConfigureAwait(false);
        if (typeHour.IsFailure)
        {
            return typeHour;
        }

        var typeMinute = await TypeIntoFieldAsync(YouTubeSelectors.ScheduleTimeInputMinute, minuteText, cancellationToken).ConfigureAwait(false);
        if (typeMinute.IsFailure)
        {
            return typeMinute;
        }

        var expectedMarker = time.Hour < 12 ? "am" : "pm";
        if (twelveHour)
        {
            var marker = await EnsureMarkerAsync(expectedMarker, cancellationToken).ConfigureAwait(false);
            if (marker.IsFailure)
            {
                return marker;
            }
        }

        return await VerifyEnteredAsync(twelveHour ? ScheduleWallClock.TwelveHour(time.Hour) : time.Hour, time.Minute, twelveHour ? expectedMarker : null, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<Result> TypeIntoFieldAsync(string selectorName, string text, CancellationToken cancellationToken)
    {
        var tap = await _ui.TapAsync(selectorName, cancellationToken).ConfigureAwait(false);
        if (tap.IsFailure)
        {
            return tap;
        }

        var selectAll = await _ui.SelectAllAsync(cancellationToken).ConfigureAwait(false);
        if (selectAll.IsFailure)
        {
            return selectAll;
        }

        return await _ui.SendTextAsync(text, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> EnsureMarkerAsync(string expected, CancellationToken cancellationToken)
    {
        var current = await ReadMarkerAsync(cancellationToken).ConfigureAwait(false);
        if (current.IsFailure)
        {
            return current.ToResult();
        }

        if (string.Equals(current.Value, expected, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        var openDropdown = await _ui.TapAsync(YouTubeSelectors.ScheduleTimeAmPmSpinner, cancellationToken).ConfigureAwait(false);
        if (openDropdown.IsFailure)
        {
            return openDropdown;
        }

        var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return dump.ToResult();
        }

        // The popup's rows are the last matching text1 nodes in the dump (the spinner's own selected-item text1 may also be listed).
        var option = dump.Value.AllNodes()
            .Where(n => string.Equals(n.ShortResourceId, "text1", StringComparison.Ordinal)
                && string.Equals(ScheduleWallClock.NormalizeMarker(n.Text), expected, StringComparison.Ordinal))
            .LastOrDefault();
        if (option is null)
        {
            return new Error(AutomationErrorCodes.SelectorNotFound, $"The a.m./p.m. dropdown offers no '{expected}' option.");
        }

        var pick = await _ui.TapNodeAsync(option, cancellationToken).ConfigureAwait(false);
        if (pick.IsFailure)
        {
            return pick;
        }

        var after = await ReadMarkerAsync(cancellationToken).ConfigureAwait(false);
        if (after.IsFailure)
        {
            return after.ToResult();
        }

        return string.Equals(after.Value, expected, StringComparison.Ordinal)
            ? Result.Success()
            : new Error(AutomationErrorCodes.VerificationFailed, $"The time dialog shows '{after.Value}' after choosing '{expected}'.");
    }

    private async Task<Result<string?>> ReadMarkerAsync(CancellationToken cancellationToken)
    {
        var spinner = await _ui.ResolveAsync(YouTubeSelectors.ScheduleTimeAmPmSpinner, cancellationToken).ConfigureAwait(false);
        if (spinner.IsFailure)
        {
            return Result<string?>.Failure(spinner.Error);
        }

        var label = spinner.Value.Node.DescendantsAndSelf().FirstOrDefault(n => string.Equals(n.ShortResourceId, "text1", StringComparison.Ordinal));
        return Result<string?>.Success(ScheduleWallClock.NormalizeMarker(label?.Text));
    }

    private async Task<Result> VerifyEnteredAsync(int hour, int minute, string? marker, CancellationToken cancellationToken)
    {
        var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
        if (dump.IsFailure)
        {
            return dump.ToResult();
        }

        var hourNode = SelectorResolver.Resolve(_ui.Catalog.GetSelector(YouTubeSelectors.ScheduleTimeInputHour), dump.Value)?.Node;
        var minuteNode = SelectorResolver.Resolve(_ui.Catalog.GetSelector(YouTubeSelectors.ScheduleTimeInputMinute), dump.Value)?.Node;
        if (hourNode is null || minuteNode is null
            || !int.TryParse(hourNode.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var shownHour)
            || !int.TryParse(minuteNode.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var shownMinute))
        {
            return new Error(AutomationErrorCodes.VerificationFailed, "The time dialog's hour and minute fields cannot be read.");
        }

        var shownMarker = SelectorResolver.Resolve(_ui.Catalog.GetSelector(YouTubeSelectors.ScheduleTimeAmPmSpinner), dump.Value)?.Node
            .DescendantsAndSelf().Select(n => ScheduleWallClock.NormalizeMarker(n.Text)).FirstOrDefault(m => m is not null);
        if (shownHour != hour || shownMinute != minute || (marker is not null && !string.Equals(shownMarker, marker, StringComparison.Ordinal)))
        {
            return new Error(
                AutomationErrorCodes.VerificationFailed,
                $"The time dialog shows {hourNode.Text}:{minuteNode.Text} {shownMarker} after typing {hour}:{minute:D2} {marker}.");
        }

        return Result.Success();
    }
}
