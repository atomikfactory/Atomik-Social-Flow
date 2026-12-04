namespace AtomikSocialFlow.Infrastructure.Adb.Locating;

/// <summary>Testable seam over the file system and environment variables used to locate <c>adb.exe</c>.</summary>
internal interface IAdbEnvironmentProbe
{
    /// <summary>True when a file exists at <paramref name="path" />.</summary>
    bool FileExists(string path);

    /// <summary>Returns the value of environment variable <paramref name="name" />, or null when unset.</summary>
    string? GetEnvironmentVariable(string name);
}

/// <summary>The real <see cref="IAdbEnvironmentProbe" />, backed by <see cref="System.IO.File" /> and
/// <see cref="System.Environment" />.</summary>
internal sealed class RealAdbEnvironmentProbe : IAdbEnvironmentProbe
{
    /// <summary>Shared stateless instance.</summary>
    public static readonly RealAdbEnvironmentProbe Instance = new();

    /// <inheritdoc />
    public bool FileExists(string path) => File.Exists(path);

    /// <inheritdoc />
    public string? GetEnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);
}
