using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Testing;

/// <summary>An <see cref="IVideoProbe" /> returning scripted results keyed by file path.</summary>
public sealed class FakeVideoProbe : IVideoProbe
{
    private readonly Dictionary<string, Result<VideoAsset>> _results = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Scripts <paramref name="filePath" /> to probe successfully as <paramref name="asset" />.</summary>
    public void AddAsset(string filePath, VideoAsset asset) => _results[filePath] = asset;

    /// <summary>Scripts <paramref name="filePath" /> to fail probing with <paramref name="error" />.</summary>
    public void AddFailure(string filePath, Error error) => _results[filePath] = Result<VideoAsset>.Failure(error);

    /// <inheritdoc />
    public Task<Result<VideoAsset>> ProbeAsync(string filePath, CancellationToken cancellationToken) =>
        Task.FromResult(_results.TryGetValue(filePath, out var result)
            ? result
            : Result<VideoAsset>.Failure(new Error("Video.NotFound", $"No probe result scripted for '{filePath}'.")));
}
