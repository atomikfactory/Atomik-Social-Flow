namespace AtomikSocialFlow.Application;

/// <summary>The minimal local file-system facts the Application layer needs, kept small and
/// synchronous so video validation never has to await simple probes. Never reads file bytes.</summary>
public interface IFileSystem
{
    /// <summary>True when a file exists at <paramref name="path" />.</summary>
    bool Exists(string path);

    /// <summary>The file size in bytes.</summary>
    long GetSize(string path);

    /// <summary>True when the file can currently be opened for reading.</summary>
    bool CanRead(string path);

    /// <summary>The file's last-write timestamp in UTC.</summary>
    DateTimeOffset GetLastWriteTimeUtc(string path);
}
