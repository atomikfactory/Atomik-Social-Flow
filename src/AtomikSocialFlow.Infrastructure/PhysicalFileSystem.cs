using AtomikSocialFlow.Application;

namespace AtomikSocialFlow.Infrastructure;

/// <summary>The real local file system. Every member is tolerant of a missing file: no
/// <see cref="System.IO.FileNotFoundException" /> or similar is ever thrown for a query about a
/// file that does not exist (<see cref="Exists" /> just reports <see langword="false" />).</summary>
public sealed class PhysicalFileSystem : IFileSystem
{
    /// <inheritdoc />
    public bool Exists(string path) => File.Exists(path);

    /// <inheritdoc />
    public long GetSize(string path)
    {
        if (!File.Exists(path))
        {
            return 0;
        }

        try
        {
            return new FileInfo(path).Length;
        }
        catch (IOException)
        {
            return 0;
        }
        catch (UnauthorizedAccessException)
        {
            return 0;
        }
    }

    /// <inheritdoc />
    public bool CanRead(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc />
    public DateTimeOffset GetLastWriteTimeUtc(string path)
    {
        if (!File.Exists(path))
        {
            return default;
        }

        try
        {
            return new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
        }
        catch (IOException)
        {
            return default;
        }
        catch (UnauthorizedAccessException)
        {
            return default;
        }
    }
}
