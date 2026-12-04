using System.Globalization;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>
/// The <see cref="IScreenRotationLock" /> adapter over <see cref="IAdbClient" />: turns auto-rotate off and
/// pins <c>user_rotation</c> to portrait (<c>settings put system ...</c>), and puts the user's values back on
/// dispose. The user's original values are first written to a marker file on the phone, so a crashed run or a
/// pulled cable is repaired by the next acquire instead of leaving the phone locked to portrait. Values are
/// validated strictly before they reach a command.
/// </summary>
public sealed partial class AdbScreenRotationLock(IAdbClient client, IClock clock, ILogger<AdbScreenRotationLock>? logger = null) : IScreenRotationLock
{
    /// <summary>Where the user's original <c>&lt;accelerometer_rotation&gt; &lt;user_rotation&gt;</c> are kept on the phone.</summary>
    internal const string MarkerPath = "/data/local/tmp/asf-rotation";

    private const string AutoRotateSetting = "accelerometer_rotation";
    private const string UserRotationSetting = "user_rotation";

    /// <summary>How long the phone gets to finish rotating before the first UI dump is taken (waited through <see cref="IClock" />, so tests do not wait).</summary>
    private static readonly TimeSpan _settleTime = TimeSpan.FromSeconds(1);

    private readonly IAdbClient _client = client;
    private readonly IClock _clock = clock;
    private readonly ILogger _logger = (ILogger?)logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    /// <inheritdoc />
    public async Task<IAsyncDisposable> AcquireAsync(string deviceSerial)
    {
        try
        {
            return await AcquireCoreAsync(deviceSerial).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            LogAcquireFailed(_logger, ex.Message);
            return NoRestore.Instance;
        }
    }

    private async Task<IAsyncDisposable> AcquireCoreAsync(string serial)
    {
        var original = await ReadMarkerAsync(serial).ConfigureAwait(false);
        if (original is not null)
        {
            // A previous run did not get to restore: the marker, not the current state, holds the user's real values.
            LogMarkerKept(_logger, original.Value.AutoRotate, original.Value.UserRotation);
        }
        else
        {
            var autoRotate = ParseAutoRotate(await GetSettingAsync(serial, AutoRotateSetting).ConfigureAwait(false));
            if (autoRotate is null)
            {
                LogUnknownSetting(_logger);
                return NoRestore.Instance;
            }

            var userRotation = ParseUserRotation(await GetSettingAsync(serial, UserRotationSetting).ConfigureAwait(false)) ?? 0;
            original = new RotationSettings(autoRotate.Value, userRotation);
            if (original.Value is { AutoRotate: 0, UserRotation: 0 })
            {
                return NoRestore.Instance;
            }

            if (!await RunAsync(serial, ShellCommand.FromArguments("sh", "-c", FormattableString.Invariant($"echo {original.Value.AutoRotate} {original.Value.UserRotation} > {MarkerPath}"))).ConfigureAwait(false))
            {
                LogMarkerWriteFailed(_logger);
                return NoRestore.Instance;
            }
        }

        // The marker exists from here on, so the handle restores even when a put below fails.
        var handle = new Restorer(this, serial, original.Value);
        var locked = await PutAsync(serial, AutoRotateSetting, 0).ConfigureAwait(false);
        locked &= await PutAsync(serial, UserRotationSetting, 0).ConfigureAwait(false);
        if (!locked)
        {
            LogLockFailed(_logger);
        }

        await _clock.DelayAsync(_settleTime, CancellationToken.None).ConfigureAwait(false);
        return handle;
    }

    private async Task RestoreAsync(string serial, RotationSettings original)
    {
        var restored = await PutAsync(serial, UserRotationSetting, original.UserRotation).ConfigureAwait(false);
        restored &= await PutAsync(serial, AutoRotateSetting, original.AutoRotate).ConfigureAwait(false);
        if (!restored)
        {
            LogRestoreFailed(_logger);
            return;
        }

        if (!await RunAsync(serial, ShellCommand.FromArguments("rm", "-f", MarkerPath)).ConfigureAwait(false))
        {
            LogMarkerDeleteFailed(_logger);
        }
    }

    private async Task<RotationSettings?> ReadMarkerAsync(string serial)
    {
        var result = await _client.ExecuteShellAsync(serial, ShellCommand.FromArguments("cat", MarkerPath), null, CancellationToken.None).ConfigureAwait(false);
        if (result.IsFailure || !result.Value.Succeeded)
        {
            return null;
        }

        var parts = result.Value.StdOut.Trim().Split(' ');
        return parts.Length == 2 && ParseAutoRotate(parts[0]) is { } autoRotate && ParseUserRotation(parts[1]) is { } userRotation
            ? new RotationSettings(autoRotate, userRotation)
            : null;
    }

    private async Task<string?> GetSettingAsync(string serial, string name)
    {
        var result = await _client.ExecuteShellAsync(serial, ShellCommand.FromArguments("settings", "get", "system", name), null, CancellationToken.None).ConfigureAwait(false);
        return result.IsSuccess && result.Value.Succeeded ? result.Value.StdOut.Trim() : null;
    }

    private Task<bool> PutAsync(string serial, string name, int value) =>
        RunAsync(serial, ShellCommand.FromArguments("settings", "put", "system", name, value.ToString(CultureInfo.InvariantCulture)));

    private async Task<bool> RunAsync(string serial, ShellCommand command)
    {
        var result = await _client.ExecuteShellAsync(serial, command, null, CancellationToken.None).ConfigureAwait(false);
        return result.IsSuccess && result.Value.Succeeded;
    }

    /// <summary>Only <c>0</c> and <c>1</c> are valid; <c>null</c> and anything else are unknown.</summary>
    private static int? ParseAutoRotate(string? text) => text is "0" or "1" ? text[0] - '0' : null;

    /// <summary>Only <c>0</c> to <c>3</c> are valid.</summary>
    private static int? ParseUserRotation(string? text) => text is "0" or "1" or "2" or "3" ? text[0] - '0' : null;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not lock the screen rotation: {Reason}")]
    private static partial void LogAcquireFailed(ILogger logger, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The phone's auto-rotate setting is unreadable; leaving the rotation alone")]
    private static partial void LogUnknownSetting(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not write the rotation marker on the phone; leaving the rotation alone")]
    private static partial void LogMarkerWriteFailed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not force portrait on the phone; the run goes on and the original rotation is still restored")]
    private static partial void LogLockFailed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not restore the phone's rotation; the marker stays so the next run can")]
    private static partial void LogRestoreFailed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete the rotation marker on the phone")]
    private static partial void LogMarkerDeleteFailed(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Found a rotation marker from an earlier run (auto-rotate {AutoRotate}, user rotation {UserRotation}); keeping its values")]
    private static partial void LogMarkerKept(ILogger logger, int autoRotate, int userRotation);

    private readonly record struct RotationSettings(int AutoRotate, int UserRotation);

    /// <summary>The handle for "nothing to restore".</summary>
    private sealed class NoRestore : IAsyncDisposable
    {
        public static readonly NoRestore Instance = new();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    /// <summary>Puts the user's values back once; later disposes do nothing and nothing here throws.</summary>
    private sealed class Restorer(AdbScreenRotationLock owner, string serial, RotationSettings original) : IAsyncDisposable
    {
        private int _disposed;

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            try
            {
                await owner.RestoreAsync(serial, original).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                LogAcquireFailed(owner._logger, ex.Message);
            }
        }
    }
}
