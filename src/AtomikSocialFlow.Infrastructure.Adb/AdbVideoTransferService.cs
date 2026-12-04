using System.Globalization;
using System.Text.RegularExpressions;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Adb;

/// <summary>
/// The <see cref="IVideoTransferService" /> adapter over <see cref="IAdbClient" />: creates the target
/// directory, pushes the file, verifies the size that actually landed on the device (<c>stat</c>,
/// falling back to <c>ls -l</c>), resets its mtime to now (<c>touch</c>) so galleries list it as the
/// newest item, registers it with MediaStore (<c>content call ... scan_file</c>), then
/// queries MediaStore for its row id (<c>content query</c>, retried briefly since indexing can lag) to
/// build the <see cref="DeviceVideoReference" /> the platform automation uses for intent-based selection.
/// </summary>
public sealed partial class AdbVideoTransferService(IAdbClient client, IClock clock, ILogger<AdbVideoTransferService>? logger = null) : IVideoTransferService
{
    private const string MediaStoreRelativePath = "Movies/AtomikSocialFlow/";

    /// <summary>An earlier copy is only removed once it is at least this old (device clock, file mtime =
    /// transfer time). A younger copy may belong to another platform of the same batch, which transfers its
    /// own copy of the video while the earlier platform's upload or review screen still uses its copy.</summary>
    private static readonly TimeSpan _minimumStaleAge = TimeSpan.FromHours(24);
    private static readonly TimeSpan _mediaStoreQueryRetryDelay = TimeSpan.FromMilliseconds(500);
    private const int MediaStoreQueryMaxAttempts = 3;

    private readonly IAdbClient _client = client;
    private readonly IClock _clock = clock;
    private readonly ILogger _logger = (ILogger?)logger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

    /// <inheritdoc />
    public async Task<Result<DeviceVideoReference>> TransferAsync(
        DeviceInfo device, VideoAsset video, string remoteFileName, IProgress<TransferProgress>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(video);
        ArgumentException.ThrowIfNullOrEmpty(remoteFileName);

        var remoteDirectory = TransferVideoUseCase.RemoteDirectory;
        var remotePath = remoteDirectory + remoteFileName;

        var mkdirResult = await _client
            .ExecuteShellAsync(device.Serial, ShellCommand.FromArguments("mkdir", "-p", remoteDirectory), null, cancellationToken)
            .ConfigureAwait(false);
        if (mkdirResult.IsFailure)
        {
            return Result<DeviceVideoReference>.Failure(mkdirResult.Error);
        }

        await RemoveStaleCopiesAsync(device.Serial, remoteDirectory, remoteFileName, cancellationToken).ConfigureAwait(false);

        var pushResult = await _client
            .PushFileAsync(device.Serial, video.FilePath, remotePath, progress, null, cancellationToken)
            .ConfigureAwait(false);
        if (pushResult.IsFailure)
        {
            return Result<DeviceVideoReference>.Failure(pushResult.Error);
        }

        var sizeResult = await VerifyRemoteSizeAsync(device.Serial, remotePath, cancellationToken).ConfigureAwait(false);
        if (sizeResult.IsFailure)
        {
            return Result<DeviceVideoReference>.Failure(sizeResult.Error);
        }

        // adb push keeps the PC file's mtime and MediaStore copies it into date_modified, which is what
        // YouTube's gallery sorts "Recents" by: a video rendered days ago would land below every newer
        // photo, out of reach of the picker's few scrolls. Stamp it "now" before scan_file reads it.
        var touchResult = await _client
            .ExecuteShellAsync(device.Serial, ShellCommand.FromArguments("touch", remotePath), null, cancellationToken)
            .ConfigureAwait(false);
        if (touchResult.IsFailure)
        {
            return Result<DeviceVideoReference>.Failure(touchResult.Error);
        }

        var mediaStorePath = ToMediaStorePath(remotePath);
        var scanResult = await _client
            .ExecuteShellAsync(device.Serial, MediaStoreCommands.BuildScanFileCommand(mediaStorePath), null, cancellationToken)
            .ConfigureAwait(false);
        if (scanResult.IsFailure)
        {
            return Result<DeviceVideoReference>.Failure(scanResult.Error);
        }

        var rowResult = await QueryMediaStoreRowAsync(device.Serial, remoteFileName, cancellationToken).ConfigureAwait(false);
        if (rowResult.IsFailure)
        {
            return Result<DeviceVideoReference>.Failure(rowResult.Error);
        }

        var row = rowResult.Value;
        return new DeviceVideoReference(remotePath, row.Id, "content://media/external/video/media/" + row.Id, sizeResult.Value);
    }

    // The expected shape of a name TransferVideoUseCase hands us: <sanitized base>_<8 hex>.<ext>. The base
    // charset is exactly what RemoteFileNameSanitizer can emit: no '/', quotes, whitespace, backslash,
    // '$' or '`' can ever reach a command, whatever the caller passes. '.' is still escaped when the base
    // is turned into the stale-name regex.
    [GeneratedRegex(@"^(?<base>[A-Za-z0-9._-]+)_(?<hex>[0-9a-f]{8})\.(?<ext>[A-Za-z0-9]{1,8})$", RegexOptions.CultureInvariant)]
    private static partial Regex NewNamePattern();

    /// <summary>Plan 12 S42: removes earlier copies of this same video (<c>&lt;base&gt;_&lt;8 hex&gt;.&lt;ext&gt;</c>, other
    /// than <paramref name="remoteFileName" />) so retries do not pile up in the gallery picker. Strictly
    /// best effort: any failure is logged and swallowed. MediaStore rows are dropped with
    /// <c>content delete</c> keyed on relative_path + _display_name (the same predicate the post-scan query
    /// uses) rather than re-scanning the deleted path, because an explicit delete does not depend on how
    /// the platform's scanner treats a missing file.</summary>
    private async Task RemoveStaleCopiesAsync(string serial, string remoteDirectory, string remoteFileName, CancellationToken cancellationToken)
    {
        var shape = NewNamePattern().Match(remoteFileName);
        if (!shape.Success)
        {
            return;
        }

        try
        {
            var staleName = new Regex(
                "^" + Regex.Escape(shape.Groups["base"].Value) + @"_[0-9a-f]{8}\." + Regex.Escape(shape.Groups["ext"].Value) + "$",
                RegexOptions.CultureInvariant,
                TimeSpan.FromSeconds(1));

            var list = await _client
                .ExecuteShellAsync(serial, ShellCommand.FromArguments("ls", "-1", remoteDirectory), null, cancellationToken)
                .ConfigureAwait(false);
            if (list.IsFailure || !list.Value.Succeeded)
            {
                LogCleanupSkipped(_logger, "listing " + remoteDirectory + " failed");
                return;
            }

            var stale = list.Value.StdOut
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(name => !string.Equals(name, remoteFileName, StringComparison.Ordinal)
                    && NewNamePattern().IsMatch(name) && staleName.IsMatch(name))
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (stale.Count == 0)
            {
                return;
            }

            var deviceNow = await ReadDeviceTimeAsync(serial, cancellationToken).ConfigureAwait(false);
            if (deviceNow is null)
            {
                LogCleanupSkipped(_logger, "the device clock could not be read");
                return;
            }

            foreach (var name in stale)
            {
                var modified = await ReadModifiedTimeAsync(serial, remoteDirectory + name, cancellationToken).ConfigureAwait(false);
                if (modified is null || modified > deviceNow || deviceNow.Value - modified.Value < _minimumStaleAge.TotalSeconds)
                {
                    continue;
                }

                var rm = await _client
                    .ExecuteShellAsync(serial, ShellCommand.FromArguments("rm", remoteDirectory + name), null, cancellationToken)
                    .ConfigureAwait(false);
                if (rm.IsFailure || !rm.Value.Succeeded)
                {
                    LogCleanupSkipped(_logger, "removing " + name + " failed");
                    continue;
                }

                var row = await _client
                    .ExecuteShellAsync(serial, MediaStoreCommands.BuildDeleteCommand(MediaStoreRelativePath, name), null, cancellationToken)
                    .ConfigureAwait(false);
                if (row.IsFailure || !row.Value.Succeeded)
                {
                    LogCleanupSkipped(_logger, "removing the MediaStore row of " + name + " failed");
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogCleanupSkipped(_logger, ex.Message);
        }
    }

    /// <summary>The device's current epoch seconds, or null when unreadable (the caller then keeps everything).</summary>
    private async Task<long?> ReadDeviceTimeAsync(string serial, CancellationToken cancellationToken)
    {
        var result = await _client
            .ExecuteShellAsync(serial, ShellCommand.FromArguments("date", "+%s"), null, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess && result.Value.Succeeded
            && long.TryParse(result.Value.StdOut.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? seconds
            : null;
    }

    /// <summary>A file's modification time in epoch seconds, or null when unreadable.</summary>
    private async Task<long?> ReadModifiedTimeAsync(string serial, string remotePath, CancellationToken cancellationToken)
    {
        var result = await _client
            .ExecuteShellAsync(serial, ShellCommand.FromArguments("stat", "-c", "%Y", remotePath), null, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess && result.Value.Succeeded
            && long.TryParse(result.Value.StdOut.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
            ? seconds
            : null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Stale-copy cleanup on the device was incomplete: {Reason}")]
    private static partial void LogCleanupSkipped(ILogger logger, string reason);

    private async Task<Result<long>> VerifyRemoteSizeAsync(string serial, string remotePath, CancellationToken cancellationToken)
    {
        var statResult = await _client
            .ExecuteShellAsync(serial, ShellCommand.FromArguments("stat", "-c", "%s", remotePath), null, cancellationToken)
            .ConfigureAwait(false);
        if (statResult.IsSuccess && statResult.Value.Succeeded
            && long.TryParse(statResult.Value.StdOut.Trim(), out var statSize))
        {
            return statSize;
        }

        var lsResult = await _client
            .ExecuteShellAsync(serial, ShellCommand.FromArguments("ls", "-l", remotePath), null, cancellationToken)
            .ConfigureAwait(false);
        if (lsResult.IsFailure)
        {
            return Result<long>.Failure(lsResult.Error);
        }

        if (lsResult.Value.Succeeded && TryParseLsSize(lsResult.Value.StdOut) is { } lsSize)
        {
            return lsSize;
        }

        return new Error(AdbErrorCodes.CommandFailed, $"Could not verify the size of '{remotePath}' on the device (stat and ls both failed).");
    }

    // toybox/coreutils "ls -l" columns: perms links owner group size date time name. The size is the
    // fifth column (index 4); falling back to "first numeric token" would wrongly match the link count.
    private const int LsSizeColumnIndex = 4;

    private static long? TryParseLsSize(string lsOutput)
    {
        var tokens = lsOutput.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length > LsSizeColumnIndex && long.TryParse(tokens[LsSizeColumnIndex], out var value) && value >= 0)
        {
            return value;
        }

        foreach (var token in tokens)
        {
            if (long.TryParse(token, out var fallback) && fallback > 0)
            {
                return fallback;
            }
        }

        return null;
    }

    private async Task<Result<MediaStoreCommands.Row>> QueryMediaStoreRowAsync(string serial, string remoteFileName, CancellationToken cancellationToken)
    {
        for (var attempt = 1; attempt <= MediaStoreQueryMaxAttempts; attempt++)
        {
            var queryResult = await _client
                .ExecuteShellAsync(serial, MediaStoreCommands.BuildQueryCommand(MediaStoreRelativePath, remoteFileName), null, cancellationToken)
                .ConfigureAwait(false);
            if (queryResult.IsFailure)
            {
                return Result<MediaStoreCommands.Row>.Failure(queryResult.Error);
            }

            var rows = MediaStoreCommands.ParseRows(queryResult.Value.StdOut);
            if (rows.Count > 0)
            {
                return rows[0];
            }

            if (attempt < MediaStoreQueryMaxAttempts)
            {
                await _clock.DelayAsync(_mediaStoreQueryRetryDelay, cancellationToken).ConfigureAwait(false);
            }
        }

        return new Error(AdbErrorCodes.CommandFailed, $"'{remoteFileName}' was not found in MediaStore after scanning.");
    }

    private static string ToMediaStorePath(string remotePath) =>
        remotePath.Replace("/sdcard/", "/storage/emulated/0/", StringComparison.Ordinal);
}
