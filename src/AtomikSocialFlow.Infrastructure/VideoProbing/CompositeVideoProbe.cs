using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.VideoProbing;

/// <summary>Tries <paramref name="primary" /> (WinRT) first; when it fails for any reason other
/// than a missing file, falls back to <paramref name="fallback" /> (ffprobe).</summary>
public sealed class CompositeVideoProbe(IVideoProbe primary, IVideoProbe fallback, ILogger<CompositeVideoProbe> logger) : IVideoProbe
{
    /// <inheritdoc />
    public async Task<Result<VideoAsset>> ProbeAsync(string filePath, CancellationToken cancellationToken)
    {
        var primaryResult = await primary.ProbeAsync(filePath, cancellationToken).ConfigureAwait(false);
        if (primaryResult.IsSuccess || primaryResult.Error.Code == VideoProbeErrorCodes.FileNotFound)
        {
            return primaryResult;
        }

        logger.LogWarning(
            "Primary video probe failed for {FilePath} ({Code}: {Message}); falling back to ffprobe.",
            filePath, primaryResult.Error.Code, primaryResult.Error.Message);

        return await fallback.ProbeAsync(filePath, cancellationToken).ConfigureAwait(false);
    }
}
