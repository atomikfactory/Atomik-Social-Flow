namespace AtomikSocialFlow.Infrastructure.Tests;

public sealed class AppDataPathsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "asf-tests-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Constructor_NoOverride_RootsUnderLocalAppData()
    {
        var paths = new AppDataPaths();

        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtomikSocialFlow");
        paths.Root.ShouldBe(expected);
    }

    [Fact]
    public void Constructor_WithOverride_UsesGivenRoot()
    {
        var paths = new AppDataPaths(_root);

        paths.Root.ShouldBe(_root);
    }

    [Fact]
    public void Constructor_WithOverride_DoesNotCreateAnyDirectoryYet()
    {
        var paths = new AppDataPaths(_root);
        _ = paths.Root;

        Directory.Exists(_root).ShouldBeFalse();
    }

    [Fact]
    public void SettingsFilePath_WhenRead_CreatesRootDirectory()
    {
        var paths = new AppDataPaths(_root);

        var settingsPath = paths.SettingsFilePath;

        settingsPath.ShouldBe(Path.Combine(_root, "settings.json"));
        Directory.Exists(_root).ShouldBeTrue();
    }

    [Fact]
    public void CatalogFilePath_WhenRead_PointsUnderRoot()
    {
        var paths = new AppDataPaths(_root);

        paths.CatalogFilePath.ShouldBe(Path.Combine(_root, "catalog.json"));
    }

    [Fact]
    public void WorkflowStateFilePath_WhenRead_CreatesStateDirectory()
    {
        var paths = new AppDataPaths(_root);

        var statePath = paths.WorkflowStateFilePath;

        statePath.ShouldBe(Path.Combine(_root, "state", "workflow.json"));
        Directory.Exists(Path.Combine(_root, "state")).ShouldBeTrue();
    }

    [Theory]
    [InlineData("logs")]
    [InlineData("diagnostics")]
    [InlineData("selectors")]
    public void DirectoryProperty_WhenRead_CreatesThatDirectory(string subfolder)
    {
        var paths = new AppDataPaths(_root);

        var directory = subfolder switch
        {
            "logs" => paths.LogsDirectory,
            "diagnostics" => paths.DiagnosticsDirectory,
            "selectors" => paths.SelectorsDirectory,
            _ => throw new InvalidOperationException(),
        };

        directory.ShouldBe(Path.Combine(_root, subfolder));
        Directory.Exists(directory).ShouldBeTrue();
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
