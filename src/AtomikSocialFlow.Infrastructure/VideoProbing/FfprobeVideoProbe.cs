using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Infrastructure.VideoProbing;

/// <summary>Probes a video file by shelling out to <c>ffprobe</c>
/// (<c>-v error -print_format json -show_format -show_streams</c>). Used as the fallback backend
/// when <see cref="WindowsMediaVideoProbe" /> cannot read the file.</summary>
public sealed class FfprobeVideoProbe : IVideoProbe
{
    private static readonly TimeSpan _processTimeout = TimeSpan.FromSeconds(15);
    private static readonly string[] _wellKnownFallbackPaths = [@"C:\Program Files\ffmpeg\bin\ffprobe.exe"];


    /// <summary>Creates a probe using <paramref name="ffprobePath" />, or an auto-located
    /// <c>ffprobe</c> (PATH, then the well-known ffmpeg install location) when omitted.</summary>
    public FfprobeVideoProbe(string? ffprobePath = null)
    {
        FfprobePath = ffprobePath ?? Locate();
    }

    /// <summary>The ffprobe executable this instance runs.</summary>
    public string FfprobePath { get; }

    /// <inheritdoc />
    public async Task<Result<VideoAsset>> ProbeAsync(string filePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            return new Error(VideoProbeErrorCodes.FileNotFound, $"File not found: {filePath}");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = FfprobePath,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        startInfo.ArgumentList.Add("-v");
        startInfo.ArgumentList.Add("error");
        startInfo.ArgumentList.Add("-print_format");
        startInfo.ArgumentList.Add("json");
        startInfo.ArgumentList.Add("-show_format");
        startInfo.ArgumentList.Add("-show_streams");
        startInfo.ArgumentList.Add(filePath);

        using var process = new Process { StartInfo = startInfo };
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);

        try
        {
            process.Start();
        }
        catch (Win32Exception ex)
        {
            return new Error(VideoProbeErrorCodes.ProbeFailed, $"Could not start ffprobe at '{FfprobePath}': {ex.Message}");
        }

        timeoutCts.CancelAfter(_processTimeout);
        var stdOutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stdErrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return new Error(VideoProbeErrorCodes.ProbeFailed, $"ffprobe timed out after {_processTimeout.TotalSeconds:F0}s.");
        }

        var stdOut = await stdOutTask.ConfigureAwait(false);
        var stdErr = await stdErrTask.ConfigureAwait(false);

        if (process.ExitCode != 0)
        {
            return new Error(VideoProbeErrorCodes.ProbeFailed, $"ffprobe exited with code {process.ExitCode}: {stdErr}");
        }

        return ParseJson(stdOut, filePath);
    }

    /// <summary>Parses ffprobe's <c>-show_format -show_streams</c> JSON output into a
    /// <see cref="VideoAsset" />. Exposed internally so the parsing logic can be unit tested
    /// against a fixture string without running the real executable.</summary>
    internal static Result<VideoAsset> ParseJson(string json, string filePath)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            return new Error(VideoProbeErrorCodes.ProbeFailed, $"Could not parse ffprobe output: {ex.Message}");
        }

        using (document)
        {
            var root = document.RootElement;
            if (!root.TryGetProperty("streams", out var streams) || !root.TryGetProperty("format", out var format))
            {
                return new Error(VideoProbeErrorCodes.ProbeFailed, "ffprobe output is missing 'streams' or 'format'.");
            }

            JsonElement? videoStream = null;
            foreach (var stream in streams.EnumerateArray())
            {
                if (stream.TryGetProperty("codec_type", out var codecType)
                    && string.Equals(codecType.GetString(), "video", StringComparison.Ordinal))
                {
                    videoStream = stream;
                    break;
                }
            }

            if (videoStream is not { } video)
            {
                return new Error(VideoProbeErrorCodes.NoVideoStream, $"No video stream found in {filePath}.");
            }

            if (!video.TryGetProperty("width", out var widthElement)
                || !video.TryGetProperty("height", out var heightElement))
            {
                return new Error(VideoProbeErrorCodes.ProbeFailed, "ffprobe video stream is missing width/height.");
            }

            var width = widthElement.GetInt32();
            var height = heightElement.GetInt32();

            var durationSeconds = format.TryGetProperty("duration", out var durationElement)
                ? double.Parse(durationElement.GetString() ?? "0", CultureInfo.InvariantCulture)
                : 0d;
            var sizeBytes = format.TryGetProperty("size", out var sizeElement)
                ? long.Parse(sizeElement.GetString() ?? "0", CultureInfo.InvariantCulture)
                : new FileInfo(filePath).Length;

            var asset = new VideoAsset(
                filePath,
                Path.GetFileName(filePath),
                sizeBytes,
                TimeSpan.FromSeconds(durationSeconds),
                width,
                height,
                WindowsMediaVideoProbe.ContainerFromExtension(filePath));

            return Result<VideoAsset>.Success(asset);
        }
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (InvalidOperationException)
        {
            // Already exited between the check and the kill; nothing to do.
        }
    }

    private static string Locate()
    {
        if (TryResolveOnPath("ffprobe", out var resolved))
        {
            return resolved;
        }

        foreach (var candidate in _wellKnownFallbackPaths)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return "ffprobe";
    }

    private static bool TryResolveOnPath(string executable, out string resolvedPath)
    {
        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var fileName = executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? executable : executable + ".exe";

        foreach (var directory in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var candidate = Path.Combine(directory.Trim('"'), fileName);
            if (File.Exists(candidate))
            {
                resolvedPath = candidate;
                return true;
            }
        }

        resolvedPath = string.Empty;
        return false;
    }
}
