using System.Text.RegularExpressions;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Diagnostics;

/// <summary>
/// A developer tool (driven from the diagnostics page) that records a screen fixture:
/// <c>hierarchy.xml</c>, <c>screenshot.png</c>, and <c>activity.txt</c> under
/// <c>&lt;targetRootFolder&gt;\&lt;appVersion&gt;\&lt;screenName&gt;\</c>, where <c>appVersion</c> is
/// the YouTube app's <c>versionName</c> read via <c>dumpsys package</c>.
/// </summary>
public sealed partial class FixtureRecorder
{
    private const string YouTubePackageName = "com.google.android.youtube";

    private readonly IAdbClient _adbClient;
    private readonly ILogger<FixtureRecorder> _logger;

    /// <summary>Creates a recorder using <paramref name="adbClient" /> to talk to the device.</summary>
    public FixtureRecorder(IAdbClient adbClient, ILogger<FixtureRecorder> logger)
    {
        _adbClient = adbClient;
        _logger = logger;
    }

    /// <summary>Records the current screen on <paramref name="serial" /> as <paramref name="screenName" />
    /// under <paramref name="targetRootFolder" />. Stops at the first failing capture (unlike
    /// <see cref="DiagnosticsBundleWriter" />, a fixture is only useful complete).</summary>
    public async Task<Result<string>> RecordAsync(
        string serial, string screenName, string targetRootFolder, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serial);
        ArgumentException.ThrowIfNullOrWhiteSpace(screenName);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetRootFolder);

        var versionResult = await GetYouTubeVersionAsync(serial, cancellationToken).ConfigureAwait(false);
        if (versionResult.IsFailure)
        {
            return Result<string>.Failure(versionResult.Error);
        }

        var folder = Path.Combine(targetRootFolder, versionResult.Value, screenName);
        Directory.CreateDirectory(folder);

        var hierarchyResult = await _adbClient.DumpUiHierarchyAsync(serial, cancellationToken).ConfigureAwait(false);
        if (hierarchyResult.IsFailure)
        {
            return Result<string>.Failure(hierarchyResult.Error);
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "hierarchy.xml"), hierarchyResult.Value.RawXml, cancellationToken)
            .ConfigureAwait(false);

        var screenshotResult = await _adbClient.TakeScreenshotAsync(serial, cancellationToken).ConfigureAwait(false);
        if (screenshotResult.IsFailure)
        {
            return Result<string>.Failure(screenshotResult.Error);
        }

        await File.WriteAllBytesAsync(Path.Combine(folder, "screenshot.png"), screenshotResult.Value.Png.ToArray(), cancellationToken)
            .ConfigureAwait(false);

        var activityResult = await _adbClient.GetCurrentActivityAsync(serial, cancellationToken).ConfigureAwait(false);
        if (activityResult.IsFailure)
        {
            return Result<string>.Failure(activityResult.Error);
        }

        await File.WriteAllTextAsync(Path.Combine(folder, "activity.txt"), activityResult.Value, cancellationToken)
            .ConfigureAwait(false);

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Recorded fixture {ScreenName} at {Folder}.", screenName, folder);
        }

        return Result<string>.Success(folder);
    }

    /// <summary>Parses <c>versionName=21.37.42</c> out of <c>dumpsys package</c> output. Exposed
    /// internally so the parser can be unit tested without a device.</summary>
    internal static Result<string> ParseVersionName(string dumpsysOutput)
    {
        var match = VersionNameRegex().Match(dumpsysOutput ?? string.Empty);
        return match.Success
            ? Result<string>.Success(match.Groups["version"].Value)
            : new Error("FixtureRecorder.VersionNotFound", "Could not find 'versionName=' in dumpsys output.");
    }

    private async Task<Result<string>> GetYouTubeVersionAsync(string serial, CancellationToken cancellationToken)
    {
        var shellResult = await _adbClient
            .ExecuteShellAsync(serial, ShellCommand.FromArguments("dumpsys", "package", YouTubePackageName), null, cancellationToken)
            .ConfigureAwait(false);

        return shellResult.IsFailure
            ? Result<string>.Failure(shellResult.Error)
            : ParseVersionName(shellResult.Value.StdOut);
    }

    [GeneratedRegex(@"versionName=(?<version>\S+)")]
    private static partial Regex VersionNameRegex();
}
