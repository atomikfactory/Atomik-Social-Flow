using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure;
using AtomikSocialFlow.Infrastructure.Diagnostics;
using AtomikSocialFlow.Presentation;

namespace AtomikSocialFlow.App.Infrastructure;

/// <summary>Adapts Infrastructure's <see cref="FixtureRecorder" /> (which also takes a target root
/// folder, so it can write straight into the committed <c>tests/Fixtures</c> layout during
/// development) to the simpler <see cref="IFixtureRecorder" /> seam the diagnostics page binds to.
/// Writes under <c>%LOCALAPPDATA%\AtomikSocialFlow\fixtures\</c> by default; move recordings into
/// <c>tests/Fixtures/youtube</c> to commit them.</summary>
public sealed class FixtureRecorderAdapter(FixtureRecorder recorder, AppDataPaths paths) : IFixtureRecorder
{
    /// <inheritdoc />
    public Task<Result<string>> RecordAsync(string serial, string screenName, CancellationToken cancellationToken) =>
        recorder.RecordAsync(serial, screenName, Path.Combine(paths.Root, "fixtures"), cancellationToken);
}
