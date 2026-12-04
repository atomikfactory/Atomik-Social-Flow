using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using AtomikSocialFlow.Infrastructure.Adb.Execution;
using AtomikSocialFlow.Infrastructure.Adb.Parsing;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>The single <see cref="IAdbClient" /> implementation, composing <see cref="IAdbLocator" />,
/// <see cref="IAdbProcessRunner" /> and the pure parsers/renderers in this project. Every device
/// command is issued with an explicit <c>-s &lt;serial&gt;</c>.</summary>
public sealed partial class AdbClient : IAdbClient
{
    internal static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _pollInterval = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan _uiDumpRetryDelay = TimeSpan.FromMilliseconds(400);
    // A not-idle dump already blocks ~10 s inside uiautomator; retrying here only multiplies the wait.
    // The UI driver owns retry/pause decisions (docs/plan/07-youtube-ui-survey.md, S3).
    private const int UiDumpMaxAttempts = 1;
    private static readonly TimeSpan _retryDelay = TimeSpan.FromMilliseconds(300);

    // Where the clipboard-paste helper (tools/android-helper/src/asf/Clip.java, built by
    // tools/build-android-helper.ps1) lands on the device and the class app_process runs. See
    // SendTextViaClipboardPasteAsync for why this exists: `input text` cannot deliver non-ASCII
    // reliably (docs/plan/10-pixel-11-field-fixes.md, F2).
    private const string HelperDexRemotePath = "/data/local/tmp/asf-clip.dex";
    private const string HelperDexMainClass = "asf.Clip";

    // The same dex's second entry point: a UI hierarchy dump without uiautomator's idle wait (DumpWithoutIdleWaitAsync).
    private const string HelperDumpMainClass = "asf.Dump";
    private const string HelperDexResourceName = "AtomikSocialFlow.Infrastructure.Adb.Resources.asf-clip.dex";

    private static readonly Lazy<byte[]> _helperDexBytes = new(LoadEmbeddedHelperDex);
    private static readonly Lazy<string> _helperDexSha256 = new(() => Convert.ToHexStringLower(SHA256.HashData(_helperDexBytes.Value)));
    private static readonly object _helperDexLocalFileLock = new();
    private static string? _helperDexLocalFilePath;

    // Which serials this AdbClient instance has already confirmed (or pushed) the helper dex to,
    // in this process's lifetime -- "push once per serial per process" (docs/plan/10, F2). AdbClient
    // is registered as a singleton, so this lives exactly as long as "once per process" implies.
    private readonly ConcurrentDictionary<string, byte> _helperDexDeployedSerials = new(StringComparer.Ordinal);

    private readonly IAdbLocator _locator;
    private readonly IAdbProcessRunner _processRunner;
    private readonly IClock _clock;
    private readonly ILogger<AdbClient> _logger;

    /// <summary>Creates a client that starts real <c>adb.exe</c> processes.</summary>
    public AdbClient(IAdbLocator locator, IClock clock, ILogger<AdbClient> logger, ILoggerFactory loggerFactory)
        : this(locator, new AdbProcessRunner(loggerFactory?.CreateLogger<AdbProcessRunner>()!), clock, logger)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
    }

    internal AdbClient(IAdbLocator locator, IAdbProcessRunner processRunner, IClock clock, ILogger<AdbClient> logger)
    {
        ArgumentNullException.ThrowIfNull(locator);
        ArgumentNullException.ThrowIfNull(processRunner);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);

        _locator = locator;
        _processRunner = processRunner;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AdbDevice>>> ListDevicesAsync(CancellationToken cancellationToken)
    {
        var outcome = await RunAsync(["devices", "-l"], DefaultTimeout, null, null, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return Result<IReadOnlyList<AdbDevice>>.Failure(outcome.Error);
        }

        if (TryMapKnownError(outcome.Value.StdErr) is { } mapped)
        {
            return Result<IReadOnlyList<AdbDevice>>.Failure(mapped);
        }

        return Result<IReadOnlyList<AdbDevice>>.Success(DeviceListParser.Parse(outcome.Value.StdOut));
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<IReadOnlyList<AdbDevice>> TrackDevicesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var located = _locator.Locate();
        if (located.IsFailure)
        {
            await foreach (var devices in PollDevicesAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return devices;
            }

            yield break;
        }

        var channel = Channel.CreateUnbounded<IReadOnlyList<AdbDevice>>();
        var buffer = new StringBuilder();
        var streamBroken = false;

        void OnChunk(string chunk)
        {
            // adb on Windows writes the stream through a text-mode stdout, so every "\n" of a frame
            // arrives as "\r\n" while the 4-hex-digit header still counts the original LF-only bytes.
            // Dropping the CRs restores the header/payload agreement; without this, each frame leaves
            // one stray "\r\n" per device line in the buffer, the next header fails to parse as hex,
            // and the stream is treated as broken after the first frame.
            buffer.Append(chunk.Replace("\r", string.Empty, StringComparison.Ordinal));
            while (true)
            {
                var frameResult = TrackDevicesParser.TryReadFrame(buffer.ToString());
                if (frameResult.IsFailure)
                {
                    streamBroken = true;
                    return;
                }

                if (frameResult.Value is not { } frame)
                {
                    return;
                }

                buffer.Remove(0, frame.ConsumedChars);
                channel.Writer.TryWrite(frame.Devices);
            }
        }

        var runTask = Task.Run(
            async () =>
            {
                try
                {
                    var result = await _processRunner
                        .RunAsync(located.Value, ["track-devices"], Timeout.InfiniteTimeSpan, null, OnChunk, cancellationToken)
                        .ConfigureAwait(false);
                    if (result.ExitCode != 0 && !result.Cancelled)
                    {
                        streamBroken = true;
                    }
                }
                catch (OperationCanceledException)
                {
                    // Normal shutdown when the caller cancels.
                }
                finally
                {
                    channel.Writer.TryComplete();
                }
            },
            CancellationToken.None);

        var sawAnyFrame = false;
        await foreach (var devices in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
        {
            sawAnyFrame = true;
            yield return devices;
        }

        await runTask.ConfigureAwait(false);

        if (cancellationToken.IsCancellationRequested)
        {
            yield break;
        }

        if (streamBroken || !sawAnyFrame)
        {
            _logger.LogDebug("adb track-devices was unavailable; falling back to polling.");
            await foreach (var devices in PollDevicesAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return devices;
            }
        }
    }

    private async IAsyncEnumerable<IReadOnlyList<AdbDevice>> PollDevicesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IReadOnlyList<AdbDevice>? previous = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            var listResult = await ListDevicesAsync(cancellationToken).ConfigureAwait(false);
            if (listResult.IsSuccess && (previous is null || !previous.SequenceEqual(listResult.Value)))
            {
                previous = listResult.Value;
                yield return listResult.Value;
            }

            await _clock.DelayAsync(_pollInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<Result<DeviceInfo>> GetDeviceInfoAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        var outcome = await RunDeviceShellAsync(serial, ["getprop"], DefaultTimeout, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return Result<DeviceInfo>.Failure(outcome.Error);
        }

        var result = outcome.Value;
        if (TryMapKnownError(result.StdErr) is { } mapped)
        {
            return Result<DeviceInfo>.Failure(mapped);
        }

        if (result.ExitCode != 0)
        {
            return new Error(AdbErrorCodes.CommandFailed, FirstNonEmpty(result.StdErr, $"getprop exited with code {result.ExitCode}."));
        }

        var props = GetPropParser.Parse(result.StdOut);
        int? sdkLevel = int.TryParse(props.GetValueOrDefault("ro.build.version.sdk"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSdk)
            ? parsedSdk
            : null;

        return new DeviceInfo(
            serial,
            NullIfEmpty(props.GetValueOrDefault("ro.product.model")),
            NullIfEmpty(props.GetValueOrDefault("ro.product.manufacturer")),
            NullIfEmpty(props.GetValueOrDefault("ro.build.version.release")),
            sdkLevel,
            DeviceState.Device,
            TransportId: null);
    }

    /// <inheritdoc />
    public async Task<Result<ShellResult>> ExecuteShellAsync(string serial, ShellCommand command, AdbOptions? options, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        ArgumentNullException.ThrowIfNull(command);

        var timeout = options?.Timeout ?? DefaultTimeout;
        var maxAttempts = Math.Max(1, (options?.MaxRetries ?? 0) + 1);
        var rendered = ShellCommandRenderer.RenderArguments(command);

        var last = Result<ShellResult>.Failure(new Error(AdbErrorCodes.CommandFailed, "No attempt was made."));
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var outcome = await RunDeviceShellAsync(serial, rendered, timeout, cancellationToken).ConfigureAwait(false);
            last = outcome.IsFailure
                ? Result<ShellResult>.Failure(outcome.Error)
                : TryMapKnownError(outcome.Value.StdErr) is { } mapped
                    ? Result<ShellResult>.Failure(mapped)
                    : Result<ShellResult>.Success(new ShellResult(outcome.Value.ExitCode, outcome.Value.StdOut, outcome.Value.StdErr, outcome.Value.Duration));

            if (last.IsSuccess || attempt == maxAttempts)
            {
                return last;
            }

            await _clock.DelayAsync(_retryDelay, cancellationToken).ConfigureAwait(false);
        }

        return last;
    }

    /// <inheritdoc />
    public async Task<Result<PushResult>> PushFileAsync(
        string serial, string localPath, string remotePath, IProgress<TransferProgress>? progress, AdbOptions? options, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        ArgumentException.ThrowIfNullOrEmpty(localPath);
        ArgumentException.ThrowIfNullOrEmpty(remotePath);

        long localSize;
        try
        {
            var info = new FileInfo(localPath);
            if (!info.Exists)
            {
                return new Error(AdbErrorCodes.LocalFileNotFound, $"'{localPath}' does not exist.");
            }

            localSize = info.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new Error(AdbErrorCodes.LocalFileNotFound, $"'{localPath}' could not be read: {ex.Message}");
        }

        var timeout = options?.Timeout ?? ComputePushTimeout(localSize);
        long? summaryBytes = null;

        void OnChunk(string chunk)
        {
            foreach (var line in chunk.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                if (PushProgressParser.TryParseProgressPercent(line) is { } percent)
                {
                    var bytes = (long)(localSize * (percent / 100.0));
                    progress?.Report(new TransferProgress(bytes, localSize));
                }
                else if (PushProgressParser.TryParseSummary(line) is { } summary)
                {
                    summaryBytes = summary.BytesTransferred;
                }
            }
        }

        var args = new[] { "-s", serial, "push", "-p", localPath, remotePath };
        var outcome = await RunAsync(args, timeout, stdoutSink: null, OnChunk, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return Result<PushResult>.Failure(outcome.Error);
        }

        var result = outcome.Value;
        if (TryMapKnownError(result.StdErr) is { } mapped)
        {
            return Result<PushResult>.Failure(mapped);
        }

        if (result.ExitCode != 0)
        {
            return new Error(AdbErrorCodes.CommandFailed, FirstNonEmpty(result.StdErr, $"adb push exited with code {result.ExitCode}."));
        }

        progress?.Report(new TransferProgress(localSize, localSize));
        return new PushResult(remotePath, summaryBytes ?? localSize, result.Duration);
    }

    /// <inheritdoc />
    public async Task<Result> PullFileAsync(string serial, string remotePath, string localPath, AdbOptions? options, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        ArgumentException.ThrowIfNullOrEmpty(remotePath);
        ArgumentException.ThrowIfNullOrEmpty(localPath);

        var timeout = options?.Timeout ?? DefaultTimeout;
        var args = new[] { "-s", serial, "pull", remotePath, localPath };
        var outcome = await RunAsync(args, timeout, null, null, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        var result = outcome.Value;
        if (TryMapKnownError(result.StdErr) is { } mapped)
        {
            return mapped;
        }

        return result.ExitCode == 0
            ? Result.Success()
            : new Error(AdbErrorCodes.CommandFailed, FirstNonEmpty(result.StdErr, $"adb pull exited with code {result.ExitCode}."));
    }

    /// <inheritdoc />
    public async Task<Result> LaunchActivityAsync(string serial, AndroidIntent intent, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        ArgumentNullException.ThrowIfNull(intent);

        IReadOnlyList<string> deviceTokens;
        if (intent.StringExtras is { } extras && extras.TryGetValue(AndroidIntent.PackageExtraKey, out var package))
        {
            // Not `monkey`: it ends by thawing the rotation, which undoes the portrait lock.
            var resolved = await ResolveLauncherComponentAsync(serial, package, cancellationToken).ConfigureAwait(false);
            if (resolved.IsFailure)
            {
                return resolved.Error;
            }

            deviceTokens = ShellCommandRenderer.RenderArguments(ShellCommand.FromArguments(
                "am", "start", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", "-f", LauncherStartFlags, "-n", resolved.Value));
        }
        else
        {
            deviceTokens = ShellCommandRenderer.RenderArguments(ShellCommand.FromArguments([.. BuildAmStartTokens(intent)]));
        }

        var outcome = await RunDeviceShellAsync(serial, deviceTokens, DefaultTimeout, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        var result = outcome.Value;
        if (TryMapKnownError(result.StdErr) is { } mapped)
        {
            return mapped;
        }

        if (result.ExitCode != 0 || result.StdOut.Contains("Error:", StringComparison.Ordinal))
        {
            return new Error(AdbErrorCodes.CommandFailed, FirstNonEmpty(result.StdErr, FirstNonEmpty(result.StdOut, "The intent could not be launched.")));
        }

        return Result.Success();
    }

    /// <summary>FLAG_ACTIVITY_NEW_TASK | FLAG_ACTIVITY_RESET_TASK_IF_NEEDED: what a launcher (and monkey) starts an app with.</summary>
    private const string LauncherStartFlags = "0x10200000";

    /// <summary>Finds the launcher activity of <paramref name="package" /> as <c>package/class</c>. Known adb errors
    /// map as everywhere else; anything unresolvable is <see cref="AdbErrorCodes.CommandFailed" />.</summary>
    private async Task<Result<string>> ResolveLauncherComponentAsync(string serial, string package, CancellationToken cancellationToken)
    {
        var tokens = ShellCommandRenderer.RenderArguments(ShellCommand.FromArguments(
            "cmd", "package", "resolve-activity", "--brief", "-a", "android.intent.action.MAIN", "-c", "android.intent.category.LAUNCHER", package));
        var outcome = await RunDeviceShellAsync(serial, tokens, DefaultTimeout, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        var result = outcome.Value;
        if (TryMapKnownError(result.StdErr) is { } mapped)
        {
            return mapped;
        }

        // Two lines: "priority=0 ... isDefault=true", then the component. "No activity found" has no component.
        var component = result.ExitCode == 0
            ? result.StdOut.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).LastOrDefault()
            : null;
        return component is not null && IsComponentOf(package, component)
            ? component
            : new Error(AdbErrorCodes.CommandFailed, $"Could not find the launcher activity of package '{package}' on the device.");
    }

    private static bool IsComponentOf(string package, string component) =>
        component.Length > package.Length + 1
        && component.StartsWith(package, StringComparison.Ordinal)
        && component[package.Length] == '/'
        && ComponentClassPattern().IsMatch(component[(package.Length + 1)..]);

    [GeneratedRegex(@"^[A-Za-z0-9_.$]+$")]
    private static partial Regex ComponentClassPattern();

    private static List<string> BuildAmStartTokens(AndroidIntent intent)
    {
        var tokens = new List<string> { "am", "start" };
        if (intent.WaitForLaunch)
        {
            tokens.Add("-W");
        }

        if (intent.Component is { Length: > 0 } component)
        {
            tokens.Add("-n");
            tokens.Add(component);
        }

        if (intent.Action is { Length: > 0 } action)
        {
            tokens.Add("-a");
            tokens.Add(action);
        }

        if (intent.MimeType is { Length: > 0 } mime)
        {
            tokens.Add("-t");
            tokens.Add(mime);
        }

        if (intent.DataUri is { Length: > 0 } data)
        {
            tokens.Add("-d");
            tokens.Add(data);
        }

        if (intent.Categories is { } categories)
        {
            foreach (var category in categories)
            {
                tokens.Add("-c");
                tokens.Add(category);
            }
        }

        if (intent.StringExtras is { } stringExtras)
        {
            foreach (var (key, value) in stringExtras)
            {
                tokens.Add("--es");
                tokens.Add(key);
                tokens.Add(value);
            }
        }

        if (intent.UriExtras is { } uriExtras)
        {
            foreach (var (key, value) in uriExtras)
            {
                tokens.Add("--eu");
                tokens.Add(key);
                tokens.Add(value);
            }
        }

        if (intent.GrantReadUriPermission)
        {
            tokens.Add("--grant-read-uri-permission");
        }

        return tokens;
    }

    /// <inheritdoc />
    public async Task<Result<RawScreenshot>> CaptureRawScreenshotAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        using var buffer = new MemoryStream();
        var args = new[] { "-s", serial, "exec-out", "screencap" };
        var outcome = await RunAsync(args, DefaultTimeout, buffer, null, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return Result<RawScreenshot>.Failure(outcome.Error);
        }

        if (TryMapKnownError(outcome.Value.StdErr) is { } mapped)
        {
            return Result<RawScreenshot>.Failure(mapped);
        }

        return ParseRawScreencap(buffer.ToArray());
    }

    /// <summary>Parses <c>screencap</c>'s raw format: little-endian width, height and pixel format, then (Android 8+)
    /// a colour-space word, then width*height RGBA quads. Only RGBA_8888 (format 1) is accepted.</summary>
    internal static Result<RawScreenshot> ParseRawScreencap(byte[] bytes)
    {
        if (bytes.Length < 12)
        {
            return new Error(AdbErrorCodes.ParseError, $"screencap returned {bytes.Length} bytes; expected a 12- or 16-byte header followed by RGBA pixels.");
        }

        var width = BitConverter.ToInt32(bytes, 0);
        var height = BitConverter.ToInt32(bytes, 4);
        var format = BitConverter.ToInt32(bytes, 8);
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384)
        {
            return new Error(AdbErrorCodes.ParseError, $"screencap header reports an implausible size {width}x{height}.");
        }

        if (format != 1)
        {
            return new Error(AdbErrorCodes.ParseError, $"screencap pixel format {format} is not RGBA_8888.");
        }

        var pixelBytes = (long)width * height * 4;
        var headerLength = bytes.Length - pixelBytes;
        if (headerLength is not (12 or 16))
        {
            return new Error(AdbErrorCodes.ParseError, $"screencap returned {bytes.Length} bytes for {width}x{height}; expected {12 + pixelBytes} or {16 + pixelBytes}.");
        }

        return new RawScreenshot(width, height, new ReadOnlyMemory<byte>(bytes, (int)headerLength, (int)pixelBytes));
    }

    /// <inheritdoc />
    public async Task<Result<Screenshot>> TakeScreenshotAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        using var buffer = new MemoryStream();
        var args = new[] { "-s", serial, "exec-out", "screencap", "-p" };
        var outcome = await RunAsync(args, DefaultTimeout, buffer, null, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return Result<Screenshot>.Failure(outcome.Error);
        }

        if (TryMapKnownError(outcome.Value.StdErr) is { } mapped)
        {
            return Result<Screenshot>.Failure(mapped);
        }

        var bytes = buffer.ToArray();
        if (bytes.Length < 8 || bytes[0] != 0x89 || bytes[1] != 0x50 || bytes[2] != 0x4E || bytes[3] != 0x47)
        {
            return new Error(AdbErrorCodes.ParseError, "The captured data is not a valid PNG.");
        }

        var (width, height) = TryParsePngDimensions(bytes);
        return new Screenshot(bytes, width, height);
    }

    private static (int? Width, int? Height) TryParsePngDimensions(byte[] png)
    {
        if (png.Length < 24 || png[12] != (byte)'I' || png[13] != (byte)'H' || png[14] != (byte)'D' || png[15] != (byte)'R')
        {
            return (null, null);
        }

        var width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
        var height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
        return (width, height);
    }

    /// <inheritdoc />
    public async Task<Result<UiHierarchy>> DumpUiHierarchyAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        var args = new[] { "-s", serial, "exec-out", "uiautomator", "dump", "/dev/tty" };
        for (var attempt = 1; attempt <= UiDumpMaxAttempts; attempt++)
        {
            var outcome = await RunAsync(args, DefaultTimeout, null, null, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                return Result<UiHierarchy>.Failure(outcome.Error);
            }

            if (TryMapKnownError(outcome.Value.StdErr) is { } mapped)
            {
                return Result<UiHierarchy>.Failure(mapped);
            }

            var parsed = UiHierarchyParser.Parse(outcome.Value.StdOut);
            if (!parsed.IsSuccess && parsed.Error.Code == AdbErrorCodes.UiNotIdle
                && await DumpWithoutIdleWaitAsync(serial, cancellationToken).ConfigureAwait(false) is { IsSuccess: true } unwaited)
            {
                return unwaited;
            }

            if (parsed.IsSuccess || parsed.Error.Code != AdbErrorCodes.UiNotIdle || attempt == UiDumpMaxAttempts)
            {
                return parsed;
            }

            // CA1873: attempt/UiDumpMaxAttempts are cheap int values, not an expensive computation.
#pragma warning disable CA1873
            _logger.LogDebug("UIAutomator was not idle (attempt {Attempt}/{MaxAttempts}); retrying.", attempt, UiDumpMaxAttempts);
#pragma warning restore CA1873
            await _clock.DelayAsync(_uiDumpRetryDelay, cancellationToken).ConfigureAwait(false);
        }

        return new Error(AdbErrorCodes.UiNotIdle, "UIAutomator did not reach an idle state after retrying.");
    }

    /// <summary>
    /// Reads the hierarchy with the on-device helper's <c>asf.Dump</c>, which connects a UiAutomation like
    /// <c>uiautomator</c> does but skips its idle wait: a screen whose video preview keeps playing (Instagram's
    /// Reels timeline on Android 17, YouTube's trim screen, TikTok's feed) never idles, yet its tree reads fine
    /// (docs/plan/10-pixel-11-field-fixes.md). Only used after <c>uiautomator dump</c> reported
    /// <see cref="AdbErrorCodes.UiNotIdle" />; any failure here is logged and the caller keeps that original error.
    /// </summary>
    private async Task<Result<UiHierarchy>> DumpWithoutIdleWaitAsync(string serial, CancellationToken cancellationToken)
    {
        var deploy = await EnsureClipboardHelperDeployedAsync(serial, cancellationToken).ConfigureAwait(false);
        if (deploy.IsFailure)
        {
            LogNoIdleDump("the helper could not be deployed: " + deploy.Error.Message);
            return Result<UiHierarchy>.Failure(deploy.Error);
        }

        var run = await ExecuteShellAsync(
            serial, ShellCommand.FromArguments($"CLASSPATH={HelperDexRemotePath}", "app_process", "/system/bin", HelperDumpMainClass), options: null, cancellationToken)
            .ConfigureAwait(false);
        if (run.IsFailure || !run.Value.Succeeded)
        {
            var reason = run.IsFailure ? run.Error.Message : FirstNonEmpty(run.Value.StdErr, $"exit code {run.Value.ExitCode}");
            LogNoIdleDump("failed: " + reason);
            return new Error(AdbErrorCodes.UiNotIdle, reason);
        }

        var parsed = UiHierarchyParser.Parse(run.Value.StdOut);
        LogNoIdleDump(parsed.IsSuccess ? "read the hierarchy without waiting for idle." : "output did not parse: " + parsed.Error.Message);
        return parsed;
    }

    private void LogNoIdleDump(string outcome)
    {
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            _logger.LogDebug("uiautomator was not idle; helper dump {Outcome}", outcome);
        }
    }

    /// <inheritdoc />
    public async Task<Result<string>> GetCurrentActivityAsync(string serial, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);

        var activitiesOutcome = await RunDeviceShellAsync(serial, ["dumpsys", "activity", "activities"], DefaultTimeout, cancellationToken).ConfigureAwait(false);
        if (activitiesOutcome.IsFailure)
        {
            return Result<string>.Failure(activitiesOutcome.Error);
        }

        if (TryMapKnownError(activitiesOutcome.Value.StdErr) is { } mappedActivities)
        {
            return Result<string>.Failure(mappedActivities);
        }

        var parsed = CurrentActivityParser.ParseActivities(activitiesOutcome.Value.StdOut);
        if (parsed.IsSuccess)
        {
            return parsed;
        }

        var windowOutcome = await RunDeviceShellAsync(serial, ["dumpsys", "window"], DefaultTimeout, cancellationToken).ConfigureAwait(false);
        if (windowOutcome.IsFailure)
        {
            return Result<string>.Failure(windowOutcome.Error);
        }

        if (TryMapKnownError(windowOutcome.Value.StdErr) is { } mappedWindow)
        {
            return Result<string>.Failure(mappedWindow);
        }

        return CurrentActivityParser.ParseWindowFocus(windowOutcome.Value.StdOut);
    }

    /// <inheritdoc />
    public Task<Result> SendTapAsync(string serial, UiPoint point, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        return RunSimpleDeviceCommandAsync(serial, ["input", "tap", Fmt(point.X), Fmt(point.Y)], cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> SendSwipeAsync(string serial, UiPoint startPoint, UiPoint endPoint, TimeSpan duration, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        return RunSimpleDeviceCommandAsync(
            serial,
            ["input", "swipe", Fmt(startPoint.X), Fmt(startPoint.Y), Fmt(endPoint.X), Fmt(endPoint.Y), Fmt((int)duration.TotalMilliseconds)],
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<Result> SendTextAsync(string serial, string text, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        ArgumentNullException.ThrowIfNull(text);

        // The WinUI multi-line TextBox writes a lone '\r' for Enter, never "\r\n"; normalizing both to
        // '\n' here (before routing) keeps AdbTextEscaper's line-splitting and the clipboard-paste
        // helper's base64 payload consistent regardless of which path a piece of text takes
        // (docs/plan/10-pixel-11-field-fixes.md, F2).
        var normalized = NormalizeLineEndings(text);

        var escaped = AdbTextEscaper.Escape(normalized);
        if (escaped.IsSuccess)
        {
            return await SendTextViaInputTextAsync(serial, escaped.Value, cancellationToken).ConfigureAwait(false);
        }

        // Pure printable ASCII (+ '\n') already went through the branch above and returned; anything
        // else (accents, curly quotes, em dashes, emoji, ...) goes through the clipboard-paste helper.
        return await SendTextViaClipboardPasteAsync(serial, normalized, cancellationToken).ConfigureAwait(false);
    }

    // The path proven on hardware (docs/hardware-test-log.md): unchanged behaviour for text
    // AdbTextEscaper accepts.
    private async Task<Result> SendTextViaInputTextAsync(string serial, IReadOnlyList<IReadOnlyList<string>> lines, CancellationToken cancellationToken)
    {
        for (var lineIndex = 0; lineIndex < lines.Count; lineIndex++)
        {
            foreach (var chunk in lines[lineIndex])
            {
                var outcome = await RunAsync(["-s", serial, "shell", "input", "text", chunk], DefaultTimeout, null, null, cancellationToken).ConfigureAwait(false);
                if (outcome.IsFailure)
                {
                    return outcome.Error;
                }

                if (TryMapKnownError(outcome.Value.StdErr) is { } mapped)
                {
                    return mapped;
                }

                if (outcome.Value.ExitCode != 0)
                {
                    return new Error(AdbErrorCodes.CommandFailed, FirstNonEmpty(outcome.Value.StdErr, "input text failed."));
                }
            }

            if (lineIndex < lines.Count - 1)
            {
                var enterResult = await PressKeyAsync(serial, AndroidKey.Enter, cancellationToken).ConfigureAwait(false);
                if (enterResult.IsFailure)
                {
                    return enterResult;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// Types text <c>input text</c> cannot deliver (non-ASCII: accents, curly quotes, em dashes,
    /// emoji, ...) by setting the device's primary clipboard through a small on-device helper
    /// (<c>tools/android-helper/src/asf/Clip.java</c>, embedded as a dex and pushed to
    /// <see cref="HelperDexRemotePath" /> once per serial per process) run with <c>app_process</c> as
    /// the shell user, then sending <see cref="AndroidKey.Paste" />. This overwrites whatever was on
    /// the phone's clipboard. Every failure along this path (deploying the helper, running it, or the
    /// helper reporting its own failure) is surfaced as <see cref="AdbErrorCodes.UnsupportedText" />,
    /// the same code the plain non-helper path would have returned, so callers keep falling back to a
    /// manual action exactly as before (see docs/plan/10-pixel-11-field-fixes.md, F2).
    /// </summary>
    private async Task<Result> SendTextViaClipboardPasteAsync(string serial, string text, CancellationToken cancellationToken)
    {
        var deployResult = await EnsureClipboardHelperDeployedAsync(serial, cancellationToken).ConfigureAwait(false);
        if (deployResult.IsFailure)
        {
            return new Error(AdbErrorCodes.UnsupportedText, $"The clipboard-paste helper could not be deployed: {deployResult.Error.Message}");
        }

        var base64Text = Convert.ToBase64String(Encoding.UTF8.GetBytes(text));
        var runCommand = ShellCommand.FromArguments($"CLASSPATH={HelperDexRemotePath}", "app_process", "/system/bin", HelperDexMainClass, base64Text);
        var runResult = await ExecuteShellAsync(serial, runCommand, options: null, cancellationToken).ConfigureAwait(false);
        if (runResult.IsFailure)
        {
            return new Error(AdbErrorCodes.UnsupportedText, $"The clipboard-paste helper could not run: {runResult.Error.Message}");
        }

        var shellResult = runResult.Value;
        if (!shellResult.Succeeded || !shellResult.StdOut.Contains("OK", StringComparison.Ordinal))
        {
            return new Error(
                AdbErrorCodes.UnsupportedText,
                "The clipboard-paste helper failed to set the clipboard: "
                    + FirstNonEmpty(shellResult.StdErr, FirstNonEmpty(shellResult.StdOut, $"exit code {shellResult.ExitCode}")));
        }

        return await PressKeyAsync(serial, AndroidKey.Paste, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Ensures <see cref="HelperDexRemotePath" /> exists on <paramref name="serial" /> with the
    /// same size as the embedded dex, checking the device only once per serial per process: the first
    /// call for a given serial stats the remote file and pushes when it is missing or a different size,
    /// then remembers the result; later calls for the same serial skip straight past.</summary>
    private async Task<Result> EnsureClipboardHelperDeployedAsync(string serial, CancellationToken cancellationToken)
    {
        if (_helperDexDeployedSerials.ContainsKey(serial))
        {
            return Result.Success();
        }

        // Compared by SHA-256, not size: a stale helper of the same size would otherwise stay in place (toybox has had
        // sha256sum since Android 6).
        var hashResult = await ExecuteShellAsync(serial, ShellCommand.FromArguments("sha256sum", HelperDexRemotePath), options: null, cancellationToken)
            .ConfigureAwait(false);
        if (hashResult.IsFailure)
        {
            return hashResult.ToResult();
        }

        var alreadyCurrent = hashResult.Value.Succeeded
            && hashResult.Value.StdOut.TrimStart().StartsWith(_helperDexSha256.Value, StringComparison.OrdinalIgnoreCase);

        if (!alreadyCurrent)
        {
            var pushResult = await PushFileAsync(serial, GetOrCreateLocalHelperDexFile(), HelperDexRemotePath, progress: null, options: null, cancellationToken)
                .ConfigureAwait(false);
            if (pushResult.IsFailure)
            {
                return pushResult.ToResult();
            }
        }

        _helperDexDeployedSerials[serial] = 0;
        return Result.Success();
    }

    /// <summary>Materializes the embedded dex to a local temp file once per process (its content never
    /// changes at runtime), so <see cref="PushFileAsync" /> -- which needs a real path on disk -- can
    /// push it. This writes to the PC's own temp directory only; it never touches the device.</summary>
    private static string GetOrCreateLocalHelperDexFile()
    {
        if (_helperDexLocalFilePath is { } cached && File.Exists(cached))
        {
            return cached;
        }

        lock (_helperDexLocalFileLock)
        {
            if (_helperDexLocalFilePath is { } cachedInLock && File.Exists(cachedInLock))
            {
                return cachedInLock;
            }

            var directory = Path.Combine(Path.GetTempPath(), "AtomikSocialFlow");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "asf-clip.dex");
            File.WriteAllBytes(path, _helperDexBytes.Value);
            _helperDexLocalFilePath = path;
            return path;
        }
    }

    private static byte[] LoadEmbeddedHelperDex()
    {
        var assembly = typeof(AdbClient).Assembly;
        using var stream = assembly.GetManifestResourceStream(HelperDexResourceName)
            ?? throw new InvalidOperationException(
                $"Embedded resource '{HelperDexResourceName}' was not found; the clipboard-paste helper dex is missing from the build "
                    + "(run tools/build-android-helper.ps1).");

        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    /// <summary>The embedded helper dex's byte count, exposed only for
    /// <c>AdbClientTests.HelperDex_EmbeddedResource_HasDexMagicAndMatchesTheCommittedSha256</c> and the
    /// "remote size already matches" test to script a realistic <c>stat</c> response without
    /// hard-coding a byte count that would drift whenever the helper is rebuilt.</summary>
    internal static long HelperDexSizeBytesForTests => _helperDexBytes.Value.LongLength;

    /// <summary>The embedded helper dex's SHA-256 (lower-case hex), exposed for tests.</summary>
    internal static string HelperDexSha256ForTests => _helperDexSha256.Value;

    private static string NormalizeLineEndings(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <inheritdoc />
    public Task<Result> PressKeyAsync(string serial, AndroidKey key, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        return RunSimpleDeviceCommandAsync(serial, ["input", "keyevent", Fmt((int)key)], cancellationToken);
    }

    /// <inheritdoc />
    public Task<Result> PressKeyCombinationAsync(string serial, IReadOnlyList<AndroidKey> keys, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(serial);
        ArgumentNullException.ThrowIfNull(keys);
        string[] tokens = ["input", "keycombination", .. keys.Select(k => Fmt((int)k))];
        return RunSimpleDeviceCommandAsync(serial, tokens, cancellationToken);
    }

    private async Task<Result> RunSimpleDeviceCommandAsync(string serial, IReadOnlyList<string> deviceTokens, CancellationToken cancellationToken)
    {
        var outcome = await RunDeviceShellAsync(serial, deviceTokens, DefaultTimeout, cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error;
        }

        var result = outcome.Value;
        if (TryMapKnownError(result.StdErr) is { } mapped)
        {
            return mapped;
        }

        return result.ExitCode == 0
            ? Result.Success()
            : new Error(AdbErrorCodes.CommandFailed, FirstNonEmpty(result.StdErr, $"Command exited with code {result.ExitCode}."));
    }

    private Task<Result<ProcessResult>> RunDeviceShellAsync(string serial, IReadOnlyList<string> rawDeviceTokens, TimeSpan timeout, CancellationToken cancellationToken)
    {
        string[] args = ["-s", serial, "shell", .. rawDeviceTokens];
        return RunAsync(args, timeout, stdoutSink: null, onStdOutChunk: null, cancellationToken);
    }

    private async Task<Result<ProcessResult>> RunAsync(
        IReadOnlyList<string> args, TimeSpan timeout, Stream? stdoutSink, Action<string>? onStdOutChunk, CancellationToken cancellationToken)
    {
        var located = _locator.Locate();
        if (located.IsFailure)
        {
            return Result<ProcessResult>.Failure(located.Error);
        }

        var result = await _processRunner.RunAsync(located.Value, args, timeout, stdoutSink, onStdOutChunk, cancellationToken).ConfigureAwait(false);
        if (result.TimedOut)
        {
            return new Error(AdbErrorCodes.Timeout, $"'adb {string.Join(' ', args)}' timed out after {timeout}.");
        }

        if (result.Cancelled)
        {
            return new Error(AdbErrorCodes.Cancelled, "The operation was cancelled.");
        }

        return Result<ProcessResult>.Success(result);
    }

    private static TimeSpan ComputePushTimeout(long sizeBytes)
    {
        const double bytesPer100Mb = 100 * 1024 * 1024;
        var seconds = 60 + (10.0 * (sizeBytes / bytesPer100Mb));
        return TimeSpan.FromSeconds(Math.Max(60, seconds));
    }

    private static string Fmt(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string FirstNonEmpty(string preferred, string fallback) =>
        string.IsNullOrWhiteSpace(preferred) ? fallback : preferred.Trim();

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static Error? TryMapKnownError(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (UnauthorizedPattern().IsMatch(text))
        {
            return new Error(AdbErrorCodes.Unauthorized, text.Trim());
        }

        if (text.Contains("device offline", StringComparison.OrdinalIgnoreCase))
        {
            return new Error(AdbErrorCodes.Offline, text.Trim());
        }

        if (DeviceNotFoundPattern().IsMatch(text) || text.Contains("no such device", StringComparison.OrdinalIgnoreCase))
        {
            return new Error(AdbErrorCodes.DeviceLost, text.Trim());
        }

        if (text.Contains("more than one device", StringComparison.OrdinalIgnoreCase) || text.Contains("more than one emulator", StringComparison.OrdinalIgnoreCase))
        {
            return new Error(AdbErrorCodes.MultipleDevices, text.Trim());
        }

        if (text.Contains("no devices/emulators found", StringComparison.OrdinalIgnoreCase) || text.Contains("no devices found", StringComparison.OrdinalIgnoreCase))
        {
            return new Error(AdbErrorCodes.NoDevices, text.Trim());
        }

        if (text.Contains("adb.exe not found", StringComparison.OrdinalIgnoreCase) || AdbNotFoundPattern().IsMatch(text))
        {
            return new Error(AdbErrorCodes.AdbNotFound, text.Trim());
        }

        return null;
    }

    [GeneratedRegex(@"device unauthorized|\bunauthorized\b", RegexOptions.IgnoreCase)]
    private static partial Regex UnauthorizedPattern();

    [GeneratedRegex(@"error: device '.*' not found", RegexOptions.IgnoreCase)]
    private static partial Regex DeviceNotFoundPattern();

    [GeneratedRegex(@"adb:?\s*(command\s+)?not found", RegexOptions.IgnoreCase)]
    private static partial Regex AdbNotFoundPattern();
}
