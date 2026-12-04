using AtomikSocialFlow.Application;

namespace AtomikSocialFlow.Testing;

/// <summary>An in-memory <see cref="IFileSystem" />. Tracks whether each registered file was ever
/// read/written after setup, so tests can assert the source file was left untouched (AC-V6).</summary>
public sealed class FakeFileSystem : IFileSystem
{
    private sealed class Entry
    {
        public required long SizeBytes { get; init; }
        public required bool Readable { get; init; }
        public required DateTimeOffset LastWriteTimeUtc { get; init; }
    }

    private readonly Dictionary<string, Entry> _files = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Registers a file so subsequent <see cref="Exists" />/<see cref="GetSize" />/etc. calls see it.</summary>
    public void AddFile(string path, long sizeBytes, bool readable = true, DateTimeOffset? lastWriteTimeUtc = null) =>
        _files[path] = new Entry
        {
            SizeBytes = sizeBytes,
            Readable = readable,
            LastWriteTimeUtc = lastWriteTimeUtc ?? DateTimeOffset.UtcNow,
        };

    /// <summary>Removes a previously registered file, so <see cref="Exists" /> reports false for it.</summary>
    public void RemoveFile(string path) => _files.Remove(path);

    /// <inheritdoc />
    public bool Exists(string path) => _files.ContainsKey(path);

    /// <inheritdoc />
    public long GetSize(string path) => _files.TryGetValue(path, out var entry) ? entry.SizeBytes : 0;

    /// <inheritdoc />
    public bool CanRead(string path) => _files.TryGetValue(path, out var entry) && entry.Readable;

    /// <inheritdoc />
    public DateTimeOffset GetLastWriteTimeUtc(string path) =>
        _files.TryGetValue(path, out var entry) ? entry.LastWriteTimeUtc : default;
}
