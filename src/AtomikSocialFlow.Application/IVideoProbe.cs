using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Probes a local video file's metadata (duration, dimensions, container) without loading
/// its bytes into managed memory.</summary>
public interface IVideoProbe
{
    /// <summary>Probes <paramref name="filePath" />, returning the facts needed to build a <see cref="VideoAsset" />.</summary>
    Task<Result<VideoAsset>> ProbeAsync(string filePath, CancellationToken cancellationToken);
}
