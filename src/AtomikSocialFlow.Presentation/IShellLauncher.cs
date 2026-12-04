namespace AtomikSocialFlow.Presentation;

/// <summary>Opens things outside the app (file explorer, browser), implemented by the WinUI app.</summary>
public interface IShellLauncher
{
    /// <summary>Opens <paramref name="path" /> in the system file explorer.</summary>
    void OpenFolder(string path);

    /// <summary>Opens <paramref name="url" /> in the default browser. Default: no-op (tests).</summary>
    void OpenUrl(string url)
    {
    }
}
