using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>The probed asset and its validation outcome, returned by <see cref="SelectVideoUseCase" />.</summary>
public sealed record VideoSelectionResult(VideoAsset Asset, VideoValidationResult Validation);

/// <summary>Probes and validates a candidate video file: checks existence/readability first (via
/// <see cref="IFileSystem" />), probes metadata only when the file can be read, then runs the pure
/// <see cref="VideoValidator" /> rules.</summary>
public sealed class SelectVideoUseCase(IFileSystem fileSystem, IVideoProbe probe)
{
    private readonly IFileSystem _fileSystem = fileSystem;
    private readonly IVideoProbe _probe = probe;

    /// <summary>Validates the file at <paramref name="filePath" /> against <paramref name="constraints" />.</summary>
    public async Task<Result<VideoSelectionResult>> ExecuteAsync(string filePath, VideoConstraints constraints, CancellationToken cancellationToken)
    {
        var exists = _fileSystem.Exists(filePath);
        var readable = exists && _fileSystem.CanRead(filePath);

        if (!readable)
        {
            var placeholder = new VideoAsset(filePath, Path.GetFileName(filePath), 0, TimeSpan.Zero, 1, 1, "unknown");
            var invalid = VideoValidator.Validate(placeholder, constraints, exists, readable);
            return new VideoSelectionResult(placeholder, invalid);
        }

        var probeResult = await _probe.ProbeAsync(filePath, cancellationToken).ConfigureAwait(false);
        if (probeResult.IsFailure)
        {
            return probeResult.Error;
        }

        var validation = VideoValidator.Validate(probeResult.Value, constraints, exists, readable);
        return new VideoSelectionResult(probeResult.Value, validation);
    }
}
