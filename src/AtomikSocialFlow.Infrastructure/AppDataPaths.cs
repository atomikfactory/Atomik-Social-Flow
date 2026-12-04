namespace AtomikSocialFlow.Infrastructure;

/// <summary>
/// Well-known file and directory locations under the app's local data root
/// (<c>%LOCALAPPDATA%\AtomikSocialFlow</c> by default; see docs/plan/02-architecture.md §5).
/// Directories are created lazily: a directory is only created on disk the first time the
/// property that points at it is read, never eagerly at construction.
/// </summary>
public sealed class AppDataPaths
{
    /// <summary>Creates paths rooted at <paramref name="root" />, or at
    /// <c>%LOCALAPPDATA%\AtomikSocialFlow</c> when <paramref name="root" /> is null. Tests should pass
    /// a unique temporary directory.</summary>
    public AppDataPaths(string? root = null)
    {
        Root = root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AtomikSocialFlow");
    }

    /// <summary>The app's local data root. Not guaranteed to exist until a directory-backed
    /// property below is read.</summary>
    public string Root { get; }

    /// <summary>The user settings file (<c>settings.json</c>).</summary>
    public string SettingsFilePath => Path.Combine(EnsureDirectory(Root), "settings.json");

    /// <summary>The music catalog file (<c>catalog.json</c>).</summary>
    public string CatalogFilePath => Path.Combine(EnsureDirectory(Root), "catalog.json");

    /// <summary>The directory holding the persisted workflow state.</summary>
    public string StateDirectory => EnsureDirectory(Path.Combine(Root, "state"));

    /// <summary>The latest workflow snapshot file (<c>state\workflow.json</c>).</summary>
    public string WorkflowStateFilePath => Path.Combine(StateDirectory, "workflow.json");

    /// <summary>The rolling log file directory (<c>logs\</c>).</summary>
    public string LogsDirectory => EnsureDirectory(Path.Combine(Root, "logs"));

    /// <summary>The directory holding per-failure diagnostics bundles (<c>diagnostics\</c>).</summary>
    public string DiagnosticsDirectory => EnsureDirectory(Path.Combine(Root, "diagnostics"));

    /// <summary>The directory holding user overrides of the embedded selector files (<c>selectors\</c>).</summary>
    public string SelectorsDirectory => EnsureDirectory(Path.Combine(Root, "selectors"));

    private static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}
