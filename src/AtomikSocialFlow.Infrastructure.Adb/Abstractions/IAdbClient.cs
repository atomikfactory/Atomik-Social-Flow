using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Infrastructure.Adb.Abstractions;

/// <summary>
/// Device-facing abstraction over the Android Debug Bridge. Nothing outside the ADB infrastructure
/// project knows how <c>adb.exe</c> is located or executed; consumers (device service, transfer service,
/// Android UI automation) only see this interface. Every failure is returned as a <see cref="Result"/>
/// whose <see cref="Error.Code"/> is one of <see cref="AdbErrorCodes"/>.
/// </summary>
public interface IAdbClient
{
    /// <summary>Lists devices known to the ADB server (<c>adb devices -l</c>), including unauthorized and offline ones.</summary>
    Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Streams device-list changes (<c>adb track-devices</c>). Implementations fall back to low-rate polling
    /// when the tracking command is unavailable. The stream ends when the token is cancelled.
    /// </summary>
    IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync(CancellationToken cancellationToken);

    /// <summary>Reads model, manufacturer, Android version and SDK level via <c>getprop</c>.</summary>
    Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken cancellationToken);

    /// <summary>Runs a shell command on the device and captures exit code, stdout and stderr.</summary>
    Task<Result<ShellResult>> ExecuteShellAsync(string serial, ShellCommand command, AdbOptions? options, CancellationToken cancellationToken);

    /// <summary>Pushes a local file to the device, reporting progress when adb emits it.</summary>
    Task<Result<PushResult>> PushFileAsync(
        string serial,
        string localPath,
        string remotePath,
        IProgress<TransferProgress>? progress,
        AdbOptions? options,
        CancellationToken cancellationToken);

    /// <summary>Pulls a file from the device to a local path.</summary>
    Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? options, CancellationToken cancellationToken);

    /// <summary>Starts an activity or sends a broadcast described by <paramref name="intent"/> (<c>am start</c> / <c>am broadcast</c>; a package launch first resolves its launcher activity with <c>cmd package resolve-activity</c>).</summary>
    Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken cancellationToken);

    /// <summary>Captures the screen as PNG bytes (<c>exec-out screencap -p</c>).</summary>
    Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken cancellationToken);

    /// <summary>Captures the screen as raw RGBA pixels (<c>exec-out screencap</c> without <c>-p</c>), for pixel
    /// read-backs where the accessibility tree is silent (FR-14 visibility radios, TikTok sliders).</summary>
    Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(string serial, CancellationToken cancellationToken);

    /// <summary>
    /// Dumps and parses the accessibility hierarchy (<c>exec-out uiautomator dump /dev/tty</c>).
    /// Returns <see cref="AdbErrorCodes.UiNotIdle"/> when UIAutomator cannot reach an idle state
    /// (typically while a video preview is playing); callers decide whether to retry or pause playback.
    /// </summary>
    Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken cancellationToken);

    /// <summary>Returns the resumed activity component name, e.g. <c>com.google.android.youtube/.app.honeycomb.Shell$HomeActivity</c>.</summary>
    Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken cancellationToken);

    /// <summary>Sends a tap at absolute screen coordinates.</summary>
    Task<Result> SendTapAsync(string serial, UiPoint point, CancellationToken cancellationToken);

    /// <summary>Sends a swipe gesture.</summary>
    Task<Result> SendSwipeAsync(string serial, UiPoint startPoint, UiPoint endPoint, TimeSpan duration, CancellationToken cancellationToken);

    /// <summary>
    /// Types text into the focused field (which must already be focused/tapped by the caller). Line
    /// endings are normalized to LF first ("\r\n" and a lone "\r" both become "\n"). Pure printable
    /// ASCII (plus "\n") is typed with <c>adb shell input text</c>, escaping spaces and shell
    /// metacharacters and sending <see cref="AndroidKey.Enter"/> between lines. Anything else
    /// (accents, curly quotes, em dashes, emoji, ...) -- which <c>input text</c> cannot deliver
    /// reliably and throws on for some Android versions -- is set on the device's primary clipboard by
    /// a small on-device helper run as the shell user, then pasted with <see cref="AndroidKey.Paste"/>;
    /// this overwrites whatever was already on the phone's clipboard. Returns
    /// <see cref="AdbErrorCodes.UnsupportedText"/> when the text could not be delivered by either path
    /// (including a helper deployment/run failure), so callers can fall back to a manual action.
    /// </summary>
    Task<Result> SendTextAsync(string serial, string text, CancellationToken cancellationToken);

    /// <summary>Presses a single key (<c>input keyevent</c>).</summary>
    Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken cancellationToken);

    /// <summary>Presses several keys simultaneously (<c>input keycombination</c>), e.g. Ctrl+A to select all.</summary>
    Task<Result> PressKeyCombinationAsync(string serial, IReadOnlyList<AndroidKey> keys, CancellationToken cancellationToken);
}
