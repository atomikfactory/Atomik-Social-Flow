namespace AtomikSocialFlow.Presentation.Tests;

/// <summary>Guards the Presentation layer's threading contract. WinUI rejects any change to a
/// bound <c>ObservableCollection</c> or observable property made off the UI thread, and a view
/// model that awaits with <c>ConfigureAwait(false)</c> resumes on a thread-pool thread, so every
/// mutation after that await throws (silently, when the caller is a fire-and-forget startup task or
/// an <c>AsyncRelayCommand</c>). View models therefore await without <c>ConfigureAwait(false)</c> and
/// rely on the UI thread's <c>DispatcherQueueSynchronizationContext</c>; the only exception is the
/// view model that consumes a background stream and marshals every mutation through
/// <see cref="IDispatcher" /> explicitly.</summary>
public sealed class UiThreadAffinityTests
{
    private static readonly string[] _explicitlyMarshallingViewModels = ["DeviceViewModel.cs"];

    [Fact]
    public void ViewModels_DoNotUseConfigureAwaitFalse_UnlessTheyMarshalThroughIDispatcher()
    {
        var presentationDirectory = Path.Combine(FindRepositoryRoot(), "src", "AtomikSocialFlow.Presentation");

        var offenders = Directory.EnumerateFiles(presentationDirectory, "*.cs", SearchOption.TopDirectoryOnly)
            .Where(file => !_explicitlyMarshallingViewModels.Contains(Path.GetFileName(file), StringComparer.Ordinal))
            .Where(file => File.ReadAllText(file).Contains("ConfigureAwait(false)", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .ToList();

        offenders.ShouldBeEmpty(
            "these view models resume off the UI thread after an await and would mutate bound state there; " +
            "drop ConfigureAwait(false) or marshal through IDispatcher and list the file as an explicit exception");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AtomikSocialFlow.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException($"AtomikSocialFlow.slnx not found above {AppContext.BaseDirectory}.");
    }
}
