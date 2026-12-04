using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AtomikSocialFlow.Presentation;

/// <summary>FR-20 (docs/plan/12): the Prepare page's "Schedule YouTube release" section. Holds the toggle,
/// the date and time the user picks (in the PC's time zone), and the inline validation. It is only ever
/// active while YouTube is among the selected platforms (and can schedule); every other platform keeps its
/// own finish. Nothing here is persisted: the toggle starts off in every session.</summary>
public sealed partial class ScheduleReleaseViewModel : ObservableObject
{
    /// <summary>The explicit warning shown next to the toggle: this is the one place the app taps a
    /// platform's final control itself.</summary>
    public const string WarningText =
        "When this is on, the app will itself tap \"Upload Short\" on the phone, but only after it has set the schedule and "
        + "read it back twice from YouTube. The Short stays not public (Scheduled) until the time you pick. "
        + "Other platforms still stop for you to publish by hand.";

    private readonly PlatformSelectionViewModel _selection;
    private readonly IClock _clock;
    private readonly ILocalTimeZone _timeZone;

    /// <summary>Creates the view model over the shared platform selection, a clock and the PC time zone.</summary>
    public ScheduleReleaseViewModel(PlatformSelectionViewModel selection, IClock clock, ILocalTimeZone timeZone)
    {
        ArgumentNullException.ThrowIfNull(selection);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(timeZone);
        _selection = selection;
        _clock = clock;
        _timeZone = timeZone;
        _releaseTime = new TimeSpan(12, 0, 0);
        _selection.PropertyChanged += (_, _) => RaiseAll();
    }

    /// <summary>The explicit warning, for XAML binding (which needs an instance property).</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from XAML, which cannot bind a constant.")]
    public string Warning => WarningText;

    /// <summary>True when YouTube is selected and can schedule, i.e. when the schedule section applies at all.</summary>
    public bool IsAvailable => _selection.Platforms.Any(p => p.IsSelected && p.Platform == Platform.YouTube && p.Capabilities.SupportsScheduledRelease);

    /// <summary>The toggle. Starts off; never persisted.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsActive))]
    private bool _isScheduleReleaseEnabled;

    /// <summary>The picked calendar date, or null until the user picks one.</summary>
    [ObservableProperty]
    private DateTimeOffset? _releaseDate;

    /// <summary>The picked time of day.</summary>
    [ObservableProperty]
    private TimeSpan _releaseTime;

    /// <summary>True when the schedule is on and applies (YouTube selected).</summary>
    public bool IsActive => IsScheduleReleaseEnabled && IsAvailable;

    /// <summary>Today in the PC time zone (the calendar's lower bound).</summary>
    public DateTimeOffset MinReleaseDate
    {
        get
        {
            var today = TimeZoneInfo.ConvertTime(_clock.UtcNow, _timeZone.Zone).Date;
            return new DateTimeOffset(today, _timeZone.Zone.GetUtcOffset(today));
        }
    }

    /// <summary>The picked instant in the PC time zone, or null while no date is picked or the local time does
    /// not exist (a DST gap). An ambiguous local time (a DST overlap) resolves to the standard-time offset, the
    /// later of the two instants.</summary>
    public DateTimeOffset? ReleaseAt
    {
        get
        {
            if (ReleaseDate is not { } date)
            {
                return null;
            }

            var local = DateTime.SpecifyKind(date.Date + ReleaseTime, DateTimeKind.Unspecified);
            if (_timeZone.Zone.IsInvalidTime(local))
            {
                return null;
            }

            return new DateTimeOffset(local, _timeZone.Zone.GetUtcOffset(local));
        }
    }

    /// <summary>"Your PC's time zone: ... (UTC-07:00). The time is converted to the phone's time zone."</summary>
    public string TimeZoneCaption
    {
        get
        {
            var zone = _timeZone.Zone;
            var offset = zone.GetUtcOffset(_clock.UtcNow);
            var sign = offset < TimeSpan.Zero ? "-" : "+";
            var text = $"{sign}{offset.Duration():hh\\:mm}";
            return $"Time zone of this PC: {zone.DisplayName} (UTC{text}). The phone's own time zone is used when the time is typed in.";
        }
    }

    /// <summary>Empty when the schedule is valid (or inactive).</summary>
    public string ReleaseValidationMessage
    {
        get
        {
            if (!IsActive)
            {
                return string.Empty;
            }

            if (ReleaseDate is null)
            {
                return "Pick a release date.";
            }

            if (ReleaseAt is not { } at)
            {
                return "That local time does not exist because the clocks change then. Pick another time.";
            }

            return ReleaseSchedule.Create(at, _clock.UtcNow).IsFailure
                ? "Pick a release time at least 15 minutes from now."
                : string.Empty;
        }
    }

    /// <summary>False while the schedule is active but invalid.</summary>
    public bool IsValid => ReleaseValidationMessage.Length == 0;

    /// <summary>The release time as shown in run feedback ("Thu, Dec 10, 2026 9:30 PM", PC time), or null when
    /// inactive or not yet a valid time.</summary>
    public string? ReleaseText => IsActive && ReleaseAt is { } at
        ? FormatLocal(at)
        : null;

    /// <summary>The finish a platform gets: the schedule for an active YouTube, otherwise the user's choice.</summary>
    public RunFinish FinishFor(Platform platform) =>
        IsActive && platform == Platform.YouTube ? RunFinish.ScheduleRelease : _selection.Finish;

    /// <summary>Builds the schedule for the run being started, evaluated against the clock now; null when
    /// inactive. A failure (no date, nonexistent time, less than 15 minutes ahead) must stop the run.</summary>
    public Result<ReleaseSchedule>? CreateSchedule()
    {
        if (!IsActive)
        {
            return null;
        }

        if (ReleaseDate is null)
        {
            return new Error("ScheduleRelease.NoDate", "Pick a release date.");
        }

        if (ReleaseAt is not { } at)
        {
            return new Error("ScheduleRelease.NonexistentTime", "That local time does not exist because the clocks change then. Pick another time.");
        }

        return ReleaseSchedule.Create(at, _clock.UtcNow);
    }

    /// <summary>Re-evaluates the validation against the current clock.</summary>
    public void Refresh() => RaiseValidation();

    /// <summary>Formats an instant in the PC's zone the way run feedback shows it.</summary>
    internal string FormatLocal(DateTimeOffset at) =>
        TimeZoneInfo.ConvertTime(at, _timeZone.Zone).ToString("ddd, MMM d, yyyy h:mm tt", CultureInfo.InvariantCulture);

    partial void OnIsScheduleReleaseEnabledChanged(bool value)
    {
        _selection.IsYouTubeReleaseScheduled = IsActive;
        RaiseValidation();
    }

    partial void OnReleaseDateChanged(DateTimeOffset? value) => RaiseValidation();

    partial void OnReleaseTimeChanged(TimeSpan value) => RaiseValidation();

    private void RaiseAll()
    {
        _selection.IsYouTubeReleaseScheduled = IsActive;
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(IsActive));
        RaiseValidation();
    }

    private void RaiseValidation()
    {
        OnPropertyChanged(nameof(ReleaseAt));
        OnPropertyChanged(nameof(ReleaseValidationMessage));
        OnPropertyChanged(nameof(IsValid));
        OnPropertyChanged(nameof(ReleaseText));
        OnPropertyChanged(nameof(TimeZoneCaption));
        OnPropertyChanged(nameof(MinReleaseDate));
    }
}
