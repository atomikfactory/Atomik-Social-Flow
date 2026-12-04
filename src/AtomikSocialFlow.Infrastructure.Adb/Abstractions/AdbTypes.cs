using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Infrastructure.Adb.Abstractions;

/// <summary>One line of <c>adb devices -l</c>.</summary>
public sealed record AdbDevice(
    string Serial,
    DeviceState State,
    string? Product,
    string? Model,
    string? Device,
    string? TransportId);

/// <summary>
/// A device shell command expressed as an argument list. Quoting for the device shell is the
/// responsibility of the ADB implementation (see <c>ShellCommand.ToShellString</c> in the implementation
/// project); call sites must never concatenate strings.
/// </summary>
public sealed class ShellCommand
{
    private ShellCommand(IReadOnlyList<string> arguments)
    {
        Arguments = arguments;
    }

    /// <summary>The executable name followed by its arguments, unquoted.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>Creates a command from an executable and its arguments, e.g. <c>FromArguments("input", "tap", "540", "2211")</c>.</summary>
    public static ShellCommand FromArguments(params string[] arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        if (arguments.Length == 0)
        {
            throw new ArgumentException("A shell command needs at least an executable name.", nameof(arguments));
        }

        if (arguments.Any(string.IsNullOrEmpty))
        {
            throw new ArgumentException("Shell command arguments must not be null or empty.", nameof(arguments));
        }

        return new ShellCommand(arguments.ToArray());
    }

    /// <inheritdoc />
    public override string ToString() => string.Join(' ', Arguments);
}

/// <summary>Captured output of a shell command.</summary>
public sealed record ShellResult(int ExitCode, string StdOut, string StdErr, TimeSpan Duration)
{
    /// <summary>True when the device-side command exited with code 0.</summary>
    public bool Succeeded => ExitCode == 0;
}

/// <summary>Outcome of a completed <c>adb push</c>.</summary>
public sealed record PushResult(string RemotePath, long BytesTransferred, TimeSpan Duration);

/// <summary>Per-command options. <c>null</c> means the implementation's defaults.</summary>
public sealed record AdbOptions(TimeSpan? Timeout = null, int MaxRetries = 0);

/// <summary>PNG screenshot bytes plus the device screen size when known.</summary>
public sealed record Screenshot(ReadOnlyMemory<byte> Png, int? Width, int? Height);

/// <summary>Uncompressed screen pixels from <c>screencap</c> without <c>-p</c> (RGBA, 8 bits per channel,
/// row-major). Used to read back UI state the accessibility tree does not expose, such as which radio
/// button of YouTube's visibility picker is filled (FR-14) or where a TikTok slider thumb sits.</summary>
public sealed record RawScreenshot(int Width, int Height, ReadOnlyMemory<byte> Rgba)
{
    /// <summary>The pixel at (<paramref name="x" />, <paramref name="y" />), or null when outside the image.</summary>
    public RgbPixel? GetPixel(int x, int y)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
        {
            return null;
        }

        var offset = ((y * Width) + x) * 4;
        if (offset + 3 >= Rgba.Length)
        {
            return null;
        }

        var span = Rgba.Span;
        return new RgbPixel(span[offset], span[offset + 1], span[offset + 2]);
    }
}

/// <summary>One screen pixel's colour.</summary>
public readonly record struct RgbPixel(byte R, byte G, byte B)
{
    /// <summary>Perceived brightness 0..255 (Rec. 601 luma).</summary>
    public int Luma => (int)((0.299 * R) + (0.587 * G) + (0.114 * B));
}

/// <summary>Absolute screen coordinate in pixels.</summary>
public readonly record struct UiPoint(int X, int Y);

/// <summary>
/// Android intent description consumed by <see cref="IAdbClient.LaunchActivityAsync"/>. Either a fully qualified
/// <see cref="Component"/> (<c>package/.Activity</c>) or <see cref="Action"/> must be set. The implementation
/// escapes <c>$</c> in component names for the device shell.
/// </summary>
public sealed record AndroidIntent(
    string? Component = null,
    string? Action = null,
    string? MimeType = null,
    string? DataUri = null,
    IReadOnlyDictionary<string, string>? StringExtras = null,
    IReadOnlyDictionary<string, string>? UriExtras = null,
    IReadOnlyList<string>? Categories = null,
    bool WaitForLaunch = true,
    bool GrantReadUriPermission = false)
{
    /// <summary>An <c>ACTION_SEND</c> of one video (<c>video/mp4</c>) to <paramref name="component" /> with the
    /// MediaStore <paramref name="contentUri" /> as <c>EXTRA_STREAM</c> and read permission granted — the way
    /// TikTok and Instagram open their editor directly on the transferred clip (docs/plan/09 §1, X1).</summary>
    public static AndroidIntent ShareVideo(string component, string contentUri) =>
        new(
            Component: component,
            Action: "android.intent.action.SEND",
            MimeType: "video/mp4",
            UriExtras: new Dictionary<string, string>(StringComparer.Ordinal) { ["android.intent.extra.STREAM"] = contentUri },
            GrantReadUriPermission: true);

    /// <summary>Launches the default launcher activity of a package: the activity is resolved with <c>cmd package resolve-activity</c>
    /// and started with <c>am start</c> (not <c>monkey</c>, which resets the screen rotation lock).</summary>
    public static AndroidIntent LaunchPackage(string packageName) =>
        new(Component: null, Action: "android.intent.action.MAIN", Categories: [AndroidIntentCategories.Launcher], StringExtras: new Dictionary<string, string>(StringComparer.Ordinal) { [PackageExtraKey] = packageName });

    /// <summary>Key under which <see cref="LaunchPackage"/> stores the target package in <see cref="StringExtras"/>.</summary>
    public const string PackageExtraKey = "__asf_package";
}

/// <summary>Well-known intent categories.</summary>
public static class AndroidIntentCategories
{
    /// <summary>android.intent.category.LAUNCHER</summary>
    public const string Launcher = "android.intent.category.LAUNCHER";
}

/// <summary>Android key codes used by the automation (subset of <c>KeyEvent</c>).</summary>
public enum AndroidKey
{
    /// <summary>KEYCODE_BACK (4)</summary>
    Back = 4,

    /// <summary>KEYCODE_HOME (3)</summary>
    Home = 3,

    /// <summary>KEYCODE_ENTER (66)</summary>
    Enter = 66,

    /// <summary>KEYCODE_DEL (67)</summary>
    Delete = 67,

    /// <summary>KEYCODE_TAB (61)</summary>
    Tab = 61,

    /// <summary>KEYCODE_WAKEUP (224)</summary>
    WakeUp = 224,

    /// <summary>KEYCODE_CTRL_LEFT (113)</summary>
    CtrlLeft = 113,

    /// <summary>KEYCODE_A (29)</summary>
    A = 29,

    /// <summary>KEYCODE_MOVE_END (123)</summary>
    MoveEnd = 123,

    /// <summary>KEYCODE_ESCAPE (111)</summary>
    Escape = 111,

    /// <summary>KEYCODE_PASTE (279): pastes the primary clipboard into the focused field. Used after the
    /// clipboard-paste helper sets the clipboard for text <c>input text</c> cannot deliver reliably
    /// (see <see cref="AdbErrorCodes.UnsupportedText" />, docs/plan/10-pixel-11-field-fixes.md F2).</summary>
    Paste = 279,
}

/// <summary>Error codes returned by <see cref="IAdbClient"/> implementations in <see cref="Error.Code"/>.</summary>
public static class AdbErrorCodes
{
    /// <summary>adb.exe could not be located.</summary>
    public const string AdbNotFound = "Adb.NotFound";

    /// <summary>No device is attached.</summary>
    public const string NoDevices = "Adb.NoDevices";

    /// <summary>The device has not accepted the USB debugging authorization prompt.</summary>
    public const string Unauthorized = "Adb.Unauthorized";

    /// <summary>The device is listed but offline.</summary>
    public const string Offline = "Adb.Offline";

    /// <summary>Several devices are attached and no serial was specified.</summary>
    public const string MultipleDevices = "Adb.MultipleDevices";

    /// <summary>The command exceeded its timeout and the process was killed.</summary>
    public const string Timeout = "Adb.Timeout";

    /// <summary>The caller cancelled; the process was killed.</summary>
    public const string Cancelled = "Adb.Cancelled";

    /// <summary>The device-side command returned a non-zero exit code or adb reported an error.</summary>
    public const string CommandFailed = "Adb.CommandFailed";

    /// <summary>The device disappeared during the command.</summary>
    public const string DeviceLost = "Adb.DeviceLost";

    /// <summary>adb output could not be parsed.</summary>
    public const string ParseError = "Adb.ParseError";

    /// <summary>UIAutomator could not get an idle state (screen is animating / video playing).</summary>
    public const string UiNotIdle = "Adb.UiNotIdle";

    /// <summary>Text could not be delivered by either of <see cref="IAdbClient.SendTextAsync"/>'s paths:
    /// <c>input text</c> (non-ASCII) or, for non-ASCII text, the clipboard-paste helper (its deployment
    /// or run failed).</summary>
    public const string UnsupportedText = "Adb.UnsupportedText";

    /// <summary>The local file to push does not exist or is unreadable.</summary>
    public const string LocalFileNotFound = "Adb.LocalFileNotFound";
}

/// <summary>Resolves the path of <c>adb.exe</c>: settings override, then PATH, then well-known SDK locations.</summary>
public interface IAdbLocator
{
    /// <summary>Returns the full path of an existing adb executable or <see cref="AdbErrorCodes.AdbNotFound"/>.</summary>
    Result<string> Locate();
}
