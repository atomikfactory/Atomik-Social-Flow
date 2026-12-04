using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;

namespace AtomikSocialFlow.Infrastructure.Adb.Locating;

/// <summary>
/// Resolves the path of <c>adb.exe</c> in order: an explicit override (settings/constructor) &gt;
/// <c>PATH</c> &gt; <c>%LOCALAPPDATA%\Android\Sdk\platform-tools</c> &gt; <c>%ANDROID_HOME%</c> /
/// <c>%ANDROID_SDK_ROOT%</c>\platform-tools &gt; <c>C:\Program Files (x86)\Android\android-sdk\platform-tools</c>.
/// </summary>
public sealed class AdbLocator : IAdbLocator
{
    private readonly string? _overridePath;
    private readonly IAdbEnvironmentProbe _probe;

    /// <summary>Creates a locator. <paramref name="overridePath" /> is normally sourced from application
    /// settings; when set it must point at a file literally named <c>adb.exe</c>.</summary>
    public AdbLocator(string? overridePath = null)
        : this(overridePath, RealAdbEnvironmentProbe.Instance)
    {
    }

    internal AdbLocator(string? overridePath, IAdbEnvironmentProbe probe)
    {
        _overridePath = overridePath;
        _probe = probe;
    }

    /// <inheritdoc />
    public Result<string> Locate()
    {
        if (!string.IsNullOrWhiteSpace(_overridePath))
        {
            return LocateOverride(_overridePath);
        }

        if (TryFindOnPath() is { } onPath)
        {
            return onPath;
        }

        if (TryCombine(_probe.GetEnvironmentVariable("LOCALAPPDATA"), "Android", "Sdk", "platform-tools") is { } localAppData)
        {
            return localAppData;
        }

        foreach (var sdkEnvironmentVariable in _sdkEnvironmentVariables)
        {
            if (TryCombine(_probe.GetEnvironmentVariable(sdkEnvironmentVariable), "platform-tools") is { } sdkRoot)
            {
                return sdkRoot;
            }
        }

        const string programFiles = @"C:\Program Files (x86)\Android\android-sdk\platform-tools\adb.exe";
        if (_probe.FileExists(programFiles))
        {
            return programFiles;
        }

        return NotFound();
    }

    private static readonly string[] _sdkEnvironmentVariables = ["ANDROID_HOME", "ANDROID_SDK_ROOT"];

    private Result<string> LocateOverride(string overridePath)
    {
        if (!string.Equals(Path.GetFileName(overridePath), "adb.exe", StringComparison.OrdinalIgnoreCase))
        {
            return new Error(AdbErrorCodes.AdbNotFound, $"The configured adb path '{overridePath}' must point at a file named adb.exe.");
        }

        return _probe.FileExists(overridePath)
            ? overridePath
            : new Error(AdbErrorCodes.AdbNotFound, $"The configured adb path '{overridePath}' does not exist.");
    }

    private string? TryFindOnPath()
    {
        var path = _probe.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string candidate;
            try
            {
                candidate = Path.Combine(directory, "adb.exe");
            }
            catch (ArgumentException)
            {
                continue;
            }

            if (_probe.FileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    private string? TryCombine(string? root, params string[] segments)
    {
        if (string.IsNullOrEmpty(root))
        {
            return null;
        }

        var candidate = Path.Combine([root, .. segments, "adb.exe"]);
        return _probe.FileExists(candidate) ? candidate : null;
    }

    private static Result<string> NotFound() =>
        new Error(AdbErrorCodes.AdbNotFound, "adb.exe could not be located. Install Android platform-tools or configure an override path in settings.");
}
