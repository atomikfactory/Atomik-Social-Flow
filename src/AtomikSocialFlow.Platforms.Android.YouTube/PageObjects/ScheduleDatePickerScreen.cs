using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The stock Android date-picker dialog opened from the schedule date field (docs/plan/12 S36): day cells carry
/// <c>content-desc="dd MMMM yyyy"</c>, "Next month"/"Previous month" move the calendar.</summary>
internal sealed class ScheduleDatePickerScreen(UiDriver ui)
{
    private const int MaxMonthSteps = 30;
    private static readonly TimeSpan _monthAnimation = TimeSpan.FromMilliseconds(300);

    private readonly UiDriver _ui = ui;

    /// <summary>Navigates to the month of <paramref name="date" /> and taps its day cell. Every step is resolved from a fresh dump.</summary>
    public async Task<Result> SelectDayAsync(DateTime date, CancellationToken cancellationToken)
    {
        var cellDescription = ScheduleWallClock.DayCellDescription(date);
        for (var step = 0; step <= MaxMonthSteps; step++)
        {
            var dump = await _ui.DumpAsync(cancellationToken).ConfigureAwait(false);
            if (dump.IsFailure)
            {
                return dump.ToResult();
            }

            var cell = dump.Value.AllNodes().FirstOrDefault(n => string.Equals(n.ContentDescription, cellDescription, StringComparison.Ordinal));
            if (cell is not null)
            {
                return await _ui.TapNodeAsync(cell, cancellationToken).ConfigureAwait(false);
            }

            var shown = ReadShownMonth(dump.Value);
            if (shown is null)
            {
                return new Error(AutomationErrorCodes.VerificationFailed, "The date picker does not show a month the automation can read.");
            }

            var months = ((date.Year - shown.Value.Year) * 12) + date.Month - shown.Value.Month;
            if (months == 0)
            {
                return new Error(AutomationErrorCodes.SelectorNotFound, $"The date picker shows the month of {cellDescription} but offers no such day.");
            }

            var move = await _ui.TapAsync(
                months > 0 ? YouTubeSelectors.ScheduleDateNextMonth : YouTubeSelectors.ScheduleDatePreviousMonth, cancellationToken).ConfigureAwait(false);
            if (move.IsFailure)
            {
                return move;
            }

            await _ui.Clock.DelayAsync(_monthAnimation, cancellationToken).ConfigureAwait(false);
        }

        return new Error(AutomationErrorCodes.SelectorNotFound, $"{cellDescription} was not reached within {MaxMonthSteps} month steps.");
    }

    /// <summary>Taps OK.</summary>
    public Task<Result> TapOkAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.ScheduleDialogOk, cancellationToken);

    private static (int Year, int Month)? ReadShownMonth(Infrastructure.Adb.Abstractions.UiHierarchy hierarchy)
    {
        foreach (var node in hierarchy.AllNodes())
        {
            if (ScheduleWallClock.TryParseDayCell(node.ContentDescription, out var year, out var month))
            {
                return (year, month);
            }
        }

        return null;
    }
}
