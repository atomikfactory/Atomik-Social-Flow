using System.Diagnostics;
using AtomikSocialFlow.Presentation;

namespace AtomikSocialFlow.App.Infrastructure;

/// <summary>The WinUI <see cref="IShellLauncher" />: file explorer and default browser through the shell.</summary>
public sealed class ShellLauncher : IShellLauncher
{
    /// <inheritdoc />
    public void OpenFolder(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        using var process = Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    /// <inheritdoc />
    public void OpenUrl(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("Only http(s) links are opened in the browser.", nameof(url));
        }

        using var process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}
