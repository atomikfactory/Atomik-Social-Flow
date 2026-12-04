using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Platforms.Android.YouTube.PageObjects;

/// <summary>The "Set visibility" picker with "Schedule" expanded (docs/plan/12 S35/S39): its date field's content-desc is the
/// current value, so the schedule can be read back from the accessibility tree.</summary>
internal sealed class SchedulePickerScreen(UiDriver ui)
{
    private readonly UiDriver _ui = ui;

    /// <summary>Taps the collapsed picker's "Schedule" expander.</summary>
    public Task<Result> TapScheduleRowAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.VisibilityScheduleRow, cancellationToken);

    /// <summary>Taps the date field, which opens the date-picker dialog.</summary>
    public Task<Result> TapDateFieldAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.ScheduleDateField, cancellationToken);

    /// <summary>Taps "Back" to return to the upload details screen.</summary>
    public Task<Result> TapBackAsync(CancellationToken cancellationToken) =>
        _ui.TapAsync(YouTubeSelectors.VisibilityBack, cancellationToken);

    /// <summary>Reads the date field's value (its content-desc), from a fresh dump.</summary>
    public async Task<Result<string>> ReadDateFieldAsync(CancellationToken cancellationToken)
    {
        var resolved = await _ui.ResolveAsync(YouTubeSelectors.ScheduleDateField, cancellationToken).ConfigureAwait(false);
        return resolved.IsFailure
            ? Result<string>.Failure(resolved.Error)
            : Result<string>.Success(resolved.Value.Node.ContentDescription);
    }
}
