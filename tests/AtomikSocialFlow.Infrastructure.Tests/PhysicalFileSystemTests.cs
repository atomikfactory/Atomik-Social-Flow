namespace AtomikSocialFlow.Infrastructure.Tests;

public sealed class PhysicalFileSystemTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Exists_MissingFile_ReturnsFalse()
    {
        var fs = new PhysicalFileSystem();

        fs.Exists(Path.Combine(_directory, "missing.txt")).ShouldBeFalse();
    }

    [Fact]
    public void GetSize_MissingFile_ReturnsZero()
    {
        var fs = new PhysicalFileSystem();

        fs.GetSize(Path.Combine(_directory, "missing.txt")).ShouldBe(0L);
    }

    [Fact]
    public void CanRead_MissingFile_ReturnsFalse()
    {
        var fs = new PhysicalFileSystem();

        fs.CanRead(Path.Combine(_directory, "missing.txt")).ShouldBeFalse();
    }

    [Fact]
    public void GetLastWriteTimeUtc_MissingFile_ReturnsDefault()
    {
        var fs = new PhysicalFileSystem();

        fs.GetLastWriteTimeUtc(Path.Combine(_directory, "missing.txt")).ShouldBe(default);
    }

    [Fact]
    public void Exists_RealFile_ReturnsTrue()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "real.txt");
        File.WriteAllText(path, "hello");
        var fs = new PhysicalFileSystem();

        fs.Exists(path).ShouldBeTrue();
        fs.GetSize(path).ShouldBe(5L);
        fs.CanRead(path).ShouldBeTrue();
    }

    [Fact]
    public void GetLastWriteTimeUtc_RealFile_MatchesFileSystem()
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "real.txt");
        File.WriteAllText(path, "hello");
        var fs = new PhysicalFileSystem();

        var expected = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
        fs.GetLastWriteTimeUtc(path).ShouldBe(expected);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
