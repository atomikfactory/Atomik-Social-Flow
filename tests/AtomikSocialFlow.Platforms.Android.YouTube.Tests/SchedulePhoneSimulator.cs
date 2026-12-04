using System.Globalization;
using System.Text.RegularExpressions;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Testing;

namespace AtomikSocialFlow.Platforms.Android.YouTube.Tests;

/// <summary>
/// A scripted phone for the schedule flow (docs/plan/12 S35-S40): an <see cref="IAdbClient" /> that answers dumps with the
/// recorded 21.47.483 fixtures (values substituted) and moves between screens when a tap lands on the right control of the
/// screen it is currently showing. Because a tap is judged against the fixture the phone is showing at that moment, a tap at a
/// stale coordinate (e.g. one taken before the keyboard moved the dialog up ~410 px) lands elsewhere or outside the dialog and
/// dismisses it, exactly as on the real phone. Every tap is recorded in <see cref="TapLog" /> together with what it hit; the
/// one that matters for FR-20 is <see cref="UploadTaps" />.
/// </summary>
internal sealed class SchedulePhoneSimulator : IAdbClient
{
    public const string UploadActivity =
        "com.google.android.youtube/com.google.android.apps.youtube.app.extensions.upload.UploadActivity";

    public const string HomeActivity = "com.google.android.youtube/.app.honeycomb.Shell$HomeActivity";

    private static readonly string _fixtures = Path.Combine(AppContext.BaseDirectory, "Fixtures", "youtube");

    private enum Screen
    {
        Details,
        Picker,
        PickerSchedule,
        DatePicker,
        TimeClock,
        TimeText,
        AmPmDropdown,
        Home,
    }

    private Screen _screen = Screen.Details;
    private bool _scheduled;
    private bool _keyboardShown;
    private string? _focusedField;
    private DateTime _pendingDate;
    private (int Year, int Month) _shownMonth;
    private string _typedHour = string.Empty;
    private string _typedMinute = string.Empty;
    private string _typedMarker = "am";

    public SchedulePhoneSimulator(DateTime? initialValue = null)
    {
        Displayed = initialValue ?? new DateTime(2026, 12, 4, 0, 0, 0);
    }

    /// <summary>The value of the schedule date field right now (what the phone would show).</summary>
    public DateTime Displayed { get; private set; }

    /// <summary>What <c>getprop persist.sys.timezone</c> answers; null makes the command fail.</summary>
    public string? TimeZoneId { get; set; } = "America/Denver";

    public bool TwentyFourHour { get; set; }

    /// <summary>OK on the time dialog closes it without changing the value.</summary>
    public bool IgnoreTimeCommit { get; set; }

    /// <summary>When the picker is re-opened after Back, the field shows the committed value plus this offset.</summary>
    public TimeSpan DriftOnReopen { get; set; }

    /// <summary>After Back and re-open the picker shows collapsed (tapping Schedule would then show the kept value).</summary>
    public bool ReopenShowsCollapsedPicker { get; set; }

    /// <summary>Text the date field shows instead of the formatted value (an unparseable one).</summary>
    public string? DateFieldTextOverride { get; set; }

    /// <summary>The upload tap does nothing visible: the phone stays on the details screen.</summary>
    public bool UploadLeavesDetailsScreen { get; set; } = true;

    /// <summary>The upload tap makes <see cref="SendTapAsync" /> report a failure (after being recorded).</summary>
    public bool UploadTapReportsFailure { get; set; }

    /// <summary>The upload tap makes <see cref="SendTapAsync" /> throw (after being recorded).</summary>
    public bool UploadTapThrows { get; set; }

    /// <summary>Start on the visibility picker instead of the review screen.</summary>
    public void StartOnPicker() => _screen = Screen.Picker;

    public List<UiPoint> Taps { get; } = [];

    /// <summary>Every tap, with the screen it was sent to and what it hit.</summary>
    public List<string> TapLog { get; } = [];

    public int UploadTaps { get; private set; }

    public bool Published => _screen == Screen.Home;

    /// <summary>Taps that landed outside a dialog and dismissed it.</summary>
    public int Dismissals { get; private set; }

    public List<string> TypedText { get; } = [];

    public int DumpCount { get; private set; }

    /// <summary>Current dump, for assertions about what the phone was showing.</summary>
    public string CurrentScreenName => _screen.ToString();

    // ---- screens -----------------------------------------------------------------------------------------------

    private static string Read(string version, string screen) =>
        File.ReadAllText(Path.Combine(_fixtures, version, screen, "hierarchy.xml"));

    private string CurrentXml()
    {
        switch (_screen)
        {
            case Screen.Details:
                return Read("21.37.42", "UploadDetailsReadyForReview");
            case Screen.Picker:
                return Read("21.47.483", "VisibilityPicker");
            case Screen.PickerSchedule:
                return WithDateField(Read("21.47.483", "VisibilityPickerScheduleExpanded"));
            case Screen.DatePicker:
                return Read("21.47.483", "ScheduleDatePicker").Replace(
                    "December 2026", $"{CultureInfo.InvariantCulture.DateTimeFormat.GetMonthName(_shownMonth.Month)} {_shownMonth.Year}", StringComparison.Ordinal);
            case Screen.TimeClock:
                return Read("21.47.483", "ScheduleTimePickerClock");
            case Screen.TimeText:
                return TimeTextXml();
            case Screen.AmPmDropdown:
                return Read("21.47.483", "ScheduleAmPmDropdown");
            default:
                return Read("21.37.42", "Home");
        }
    }

    private string WithDateField(string xml)
    {
        var text = DateFieldTextOverride ?? FormatField(Displayed);
        return Regex.Replace(xml, "content-desc=\"[A-Z][a-z]{2} \\d{1,2}, \\d{4}, [^\"]*\"", $"content-desc=\"{text}\"");
    }

    private string FormatField(DateTime value)
    {
        var date = value.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
        return TwentyFourHour
            ? $"{date}, {value:HH:mm}"
            : $"{date}, {TwelveHour(value.Hour)}:{value.Minute:D2} {(value.Hour < 12 ? "a.m." : "p.m.")}";
    }

    private static int TwelveHour(int hour) => hour % 12 == 0 ? 12 : hour % 12;

    private string TimeTextXml()
    {
        var xml = Read("21.47.483", _keyboardShown ? "ScheduleTimePickerTextKeyboard" : "ScheduleTimePickerText");
        xml = SetText(xml, "android:id/input_hour", _typedHour);
        xml = SetText(xml, "android:id/input_minute", _typedMinute);
        if (TwentyFourHour)
        {
            return Regex.Replace(xml, "<node [^>]*am_pm_spinner[^>]*>.*?</node>", string.Empty, RegexOptions.Singleline);
        }

        return SetText(xml, "android:id/text1", _typedMarker == "am" ? "a.m." : "p.m.");
    }

    private static string SetText(string xml, string resourceId, string text) =>
        Regex.Replace(xml, $"text=\"[^\"]*\"( resource-id=\"{Regex.Escape(resourceId)}\")", $"text=\"{text}\"$1");

    private UiHierarchy Current() => FixtureLoader.ParseHierarchy(CurrentXml());

    // ---- IAdbClient: dumps, activity, shell --------------------------------------------------------------------

    public Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken cancellationToken)
    {
        DumpCount++;
        return Task.FromResult(Result<UiHierarchy>.Success(Current()));
    }

    public Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken cancellationToken) =>
        Task.FromResult(Result<string>.Success(_screen == Screen.Home ? HomeActivity : UploadActivity));

    public Task<Result<ShellResult>> ExecuteShellAsync(string serial, ShellCommand command, AdbOptions? options, CancellationToken cancellationToken)
    {
        ShellLog.Add(command.ToString());
        if (command.Arguments is ["getprop", "persist.sys.timezone"])
        {
            return Task.FromResult(TimeZoneId is null
                ? Result<ShellResult>.Failure(new Error("Adb.ShellFailed", "getprop failed"))
                : Result<ShellResult>.Success(new ShellResult(0, TimeZoneId + "\n", string.Empty, TimeSpan.Zero)));
        }

        return Task.FromResult(Result<ShellResult>.Success(new ShellResult(0, string.Empty, string.Empty, TimeSpan.Zero)));
    }

    public List<string> ShellLog { get; } = [];

    // ---- IAdbClient: input -------------------------------------------------------------------------------------

    public Task<Result> SendTapAsync(string serial, UiPoint point, CancellationToken cancellationToken)
    {
        Taps.Add(point);
        var hierarchy = Current();
        var before = _screen;
        var hit = HandleTap(hierarchy, point, out var uploadTapped);
        TapLog.Add($"{before}:{hit}");
        if (uploadTapped)
        {
            UploadTaps++;
            if (UploadTapThrows)
            {
                throw new InvalidOperationException("adb connection lost");
            }

            if (UploadTapReportsFailure)
            {
                return Task.FromResult(Result.Failure(new Error("Adb.TapFailed", "device offline")));
            }
        }

        return Task.FromResult(Result.Success());
    }

    public Task<Result> SendTextAsync(string serial, string text, CancellationToken cancellationToken)
    {
        TypedText.Add(text);
        switch (_focusedField)
        {
            case "hour":
                _typedHour = text;
                break;
            case "minute":
                _typedMinute = text;
                break;
        }

        return Task.FromResult(Result.Success());
    }

    public Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken cancellationToken) => Task.FromResult(Result.Success());

    public Task<Result> PressKeyCombinationAsync(string serial, IReadOnlyList<AndroidKey> keys, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());

    public Task<Result> SendSwipeAsync(string serial, UiPoint startPoint, UiPoint endPoint, TimeSpan duration, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Success());

    // ---- tap handling ------------------------------------------------------------------------------------------

    private static bool Over(UiHierarchy h, string resourceId, UiPoint p) =>
        h.AllNodes().Any(n => string.Equals(n.ShortResourceId, resourceId, StringComparison.Ordinal) && n.Bounds.Contains(p));

    private static bool OverDesc(UiHierarchy h, string desc, UiPoint p) =>
        h.AllNodes().Any(n => n.ContentDescription == desc && n.Bounds.Contains(p));

    private static List<UiNode> NafRows(UiHierarchy h, string container) =>
        h.FindByResourceId(container)!.DescendantsAndSelf().Where(n => n.NotAccessibilityFriendly).ToList();

    private string HandleTap(UiHierarchy h, UiPoint p, out bool uploadTapped)
    {
        uploadTapped = false;
        switch (_screen)
        {
            case Screen.Details:
                if (Over(h, "upload_bottom_button", p))
                {
                    uploadTapped = true;
                    if (UploadLeavesDetailsScreen)
                    {
                        _screen = Screen.Home;
                    }

                    return "uploadButton";
                }

                if (NafRows(h, "scroll_container")[0].Bounds.Contains(p))
                {
                    if (_scheduled && !ReopenShowsCollapsedPicker)
                    {
                        Displayed += DriftOnReopen;
                        _screen = Screen.PickerSchedule;
                    }
                    else
                    {
                        _screen = Screen.Picker;
                    }

                    return "visibilityRow";
                }

                return "other";

            case Screen.Picker:
                if (OverDesc(h, "Back", p))
                {
                    _screen = Screen.Details;
                    return "back";
                }

                if (NafRows(h, "elements_view_container")[4].Bounds.Contains(p))
                {
                    _screen = Screen.PickerSchedule;
                    return "scheduleRow";
                }

                return "otherRow";

            case Screen.PickerSchedule:
                if (OverDesc(h, "Back", p))
                {
                    _scheduled = true;
                    _screen = Screen.Details;
                    return "back";
                }

                if (h.AllNodes().Any(n => n.ContentDescription.Contains(", 20", StringComparison.Ordinal) && n.Bounds.Contains(p)))
                {
                    _pendingDate = Displayed.Date;
                    _shownMonth = (Displayed.Year, Displayed.Month);
                    _screen = Screen.DatePicker;
                    return "dateField";
                }

                return "nothing";

            case Screen.DatePicker:
                return HandleDatePickerTap(h, p);

            case Screen.TimeClock:
                if (OutsideDialog(h, p))
                {
                    return Dismiss(Screen.PickerSchedule);
                }

                if (Over(h, "toggle_mode", p))
                {
                    var shown = Displayed;
                    _typedHour = TwentyFourHour ? $"{shown.Hour:D2}" : TwelveHour(shown.Hour).ToString(CultureInfo.InvariantCulture);
                    _typedMinute = $"{shown.Minute:D2}";
                    _typedMarker = shown.Hour < 12 ? "am" : "pm";
                    _keyboardShown = false;
                    _screen = Screen.TimeText;
                    return "toggleMode";
                }

                if (Over(h, "button2", p))
                {
                    _screen = Screen.PickerSchedule;
                    return "cancel";
                }

                return "clock";

            case Screen.TimeText:
                return HandleTimeTextTap(h, p);

            case Screen.AmPmDropdown:
                foreach (var option in h.AllNodes().Where(n => n.ShortResourceId == "text1"))
                {
                    if (option.Bounds.Contains(p))
                    {
                        _typedMarker = option.Text.StartsWith('p') ? "pm" : "am";
                        _screen = Screen.TimeText;
                        return $"option:{option.Text}";
                    }
                }

                _screen = Screen.TimeText;
                return "dropdownDismissed";

            default:
                return "home";
        }
    }

    private string HandleDatePickerTap(UiHierarchy h, UiPoint p)
    {
        if (OutsideDialog(h, p))
        {
            return Dismiss(Screen.PickerSchedule);
        }

        if (Over(h, "next", p))
        {
            _shownMonth = _shownMonth.Month == 12 ? (_shownMonth.Year + 1, 1) : (_shownMonth.Year, _shownMonth.Month + 1);
            return "nextMonth";
        }

        if (Over(h, "prev", p))
        {
            _shownMonth = _shownMonth.Month == 1 ? (_shownMonth.Year - 1, 12) : (_shownMonth.Year, _shownMonth.Month - 1);
            return "previousMonth";
        }

        if (Over(h, "button2", p))
        {
            _screen = Screen.PickerSchedule;
            return "cancel";
        }

        if (Over(h, "button1", p))
        {
            _screen = Screen.TimeClock;
            return "ok";
        }

        foreach (var cell in h.AllNodes().Where(n => n.ContentDescription.Length > 0 && n.Bounds.Contains(p)))
        {
            if (DateTime.TryParseExact(cell.ContentDescription, "dd MMMM yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                _pendingDate = day;
                return $"day:{cell.ContentDescription}";
            }
        }

        return "dialog";
    }

    private string HandleTimeTextTap(UiHierarchy h, UiPoint p)
    {
        if (OutsideDialog(h, p))
        {
            _keyboardShown = false;
            return Dismiss(Screen.PickerSchedule);
        }

        if (Over(h, "input_hour", p))
        {
            _focusedField = "hour";
            _keyboardShown = true;
            return "hourField";
        }

        if (Over(h, "input_minute", p))
        {
            _focusedField = "minute";
            _keyboardShown = true;
            return "minuteField";
        }

        if (Over(h, "am_pm_spinner", p))
        {
            _screen = Screen.AmPmDropdown;
            return "amPmSpinner";
        }

        if (Over(h, "button2", p))
        {
            _keyboardShown = false;
            _screen = Screen.PickerSchedule;
            return "cancel";
        }

        if (Over(h, "button1", p))
        {
            _keyboardShown = false;
            _screen = Screen.PickerSchedule;
            if (!IgnoreTimeCommit)
            {
                var hour = int.Parse(_typedHour, CultureInfo.InvariantCulture);
                if (!TwentyFourHour)
                {
                    hour = (hour % 12) + (_typedMarker == "pm" ? 12 : 0);
                }

                Displayed = _pendingDate.AddHours(hour).AddMinutes(int.Parse(_typedMinute, CultureInfo.InvariantCulture));
            }

            return "ok";
        }

        return "dialog";
    }

    private static bool OutsideDialog(UiHierarchy h, UiPoint p)
    {
        var content = h.FindByResourceId("content");
        return content is not null && !content.Bounds.Contains(p);
    }

    private string Dismiss(Screen to)
    {
        Dismissals++;
        _screen = to;
        return "outsideDialogDismissed";
    }

    // ---- IAdbClient: the rest is never used by the schedule flow ----------------------------------------------

    public Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<PushResult>> PushFileAsync(
        string serial, string localPath, string remotePath, IProgress<TransferProgress>? progress, AdbOptions? options, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? options, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(string serial, CancellationToken cancellationToken) => throw new NotSupportedException();
}
