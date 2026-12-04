namespace AtomikSocialFlow.Presentation;

/// <summary>Native file pickers, implemented by the WinUI app. Every method returns the chosen
/// full path, or null when the user cancelled.</summary>
public interface IFilePicker
{
    /// <summary>Picks one video file (mp4, mov, webm, ...).</summary>
    Task<string?> PickVideoFileAsync(CancellationToken cancellationToken);

    /// <summary>Picks an existing <c>.json</c> file to read (catalog import).</summary>
    Task<string?> PickJsonFileToOpenAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    /// <summary>Picks where to write a <c>.json</c> file (catalog export); <paramref name="suggestedFileName" /> is pre-filled.</summary>
    Task<string?> PickJsonFileToSaveAsync(string suggestedFileName, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    /// <summary>Picks an <c>adb.exe</c> (Settings, adb path override).</summary>
    Task<string?> PickExecutableAsync(CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}
