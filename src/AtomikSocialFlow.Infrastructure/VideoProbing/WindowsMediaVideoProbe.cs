using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using Windows.Storage;

namespace AtomikSocialFlow.Infrastructure.VideoProbing;

/// <summary>Probes a video file's metadata using the WinRT <c>Windows.Storage</c> /
/// <c>Windows.Storage.FileProperties</c> APIs. No external tool is required. This is the primary
/// backend; <see cref="FfprobeVideoProbe" /> is the fallback for formats WinRT cannot read.</summary>
public sealed class WindowsMediaVideoProbe : IVideoProbe
{
    /// <inheritdoc />
    public async Task<Result<VideoAsset>> ProbeAsync(string filePath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        if (!File.Exists(filePath))
        {
            return new Error(VideoProbeErrorCodes.FileNotFound, $"File not found: {filePath}");
        }

#pragma warning disable CA1031 // WinRT/COM interop surfaces many undocumented exception types (COMException HRESULTs, etc.)
        // for unsupported codecs/containers; a probe adapter must fail gracefully on all of them, not crash the workflow.
        try
        {
            // StorageFile.GetFileFromPathAsync needs a normalized Windows path (backslashes, no "."/".."
            // segments) and throws "The specified path is invalid" on one built with forward slashes, even
            // though File.Exists above and every other .NET file API tolerate '/' as a separator on Windows.
            var normalizedPath = Path.GetFullPath(filePath);
            var storageFile = await StorageFile.GetFileFromPathAsync(normalizedPath).AsTask(cancellationToken).ConfigureAwait(false);
            var videoProperties = await storageFile.Properties.GetVideoPropertiesAsync().AsTask(cancellationToken).ConfigureAwait(false);

            if (videoProperties.Width == 0 || videoProperties.Height == 0)
            {
                return new Error(VideoProbeErrorCodes.NoVideoStream, $"No video stream found in {filePath}.");
            }

            var basicProperties = await storageFile.GetBasicPropertiesAsync().AsTask(cancellationToken).ConfigureAwait(false);
            var container = ContainerFromExtension(filePath);

            return new VideoAsset(
                filePath,
                Path.GetFileName(filePath),
                checked((long)basicProperties.Size),
                videoProperties.Duration,
                checked((int)videoProperties.Width),
                checked((int)videoProperties.Height),
                container);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new Error(VideoProbeErrorCodes.ProbeFailed, $"WinRT probe failed for {filePath}: {ex.Message}");
        }
#pragma warning restore CA1031
    }

    internal static string ContainerFromExtension(string filePath) =>
        Path.GetExtension(filePath).TrimStart('.').ToLowerInvariant();
}
