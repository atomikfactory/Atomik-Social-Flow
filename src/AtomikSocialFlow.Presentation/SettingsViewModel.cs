using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using AtomikSocialFlow.Infrastructure.Adb.Abstractions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Backs the Settings page: adb location (resolved path or a clear "not found", override
/// with Browse), default audio mix, the draft switch, and the data folder.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsStore _settingsStore;
    private readonly IAdbLocator? _adbLocator;
    private readonly IFilePicker? _filePicker;
    private readonly IShellLauncher? _shellLauncher;

    /// <summary>Creates the view model. The optional collaborators light up the adb status line,
    /// the Browse button and the "Open data folder" button.</summary>
    public SettingsViewModel(ISettingsStore settingsStore, IAdbLocator? adbLocator = null, IFilePicker? filePicker = null, IShellLauncher? shellLauncher = null)
    {
        _settingsStore = settingsStore;
        _adbLocator = adbLocator;
        _filePicker = filePicker;
        _shellLauncher = shellLauncher;
        RefreshAdbStatus();
    }

    [ObservableProperty]
    private string? _adbPathOverride;

    [ObservableProperty]
    private int _defaultOriginalVolume = AudioMix.Default.OriginalVolume.Value;

    [ObservableProperty]
    private int _defaultAddedMusicVolume = AudioMix.Default.AddedMusicVolume.Value;

    [ObservableProperty]
    private string? _error;

    [ObservableProperty]
    private bool _discardExistingDraftOnEntry;

    /// <summary>Confirmation shown after a successful save (null until then, cleared on the next
    /// attempt). The adb path and the draft switch are read once at startup, so it also says a
    /// restart is needed.</summary>
    [ObservableProperty]
    private string? _statusMessage;

    /// <summary>Where adb.exe was found, as the app itself resolves it right now (override, PATH,
    /// SDK folders); null when it could not be located.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAdbFound))]
    private string? _resolvedAdbPath;

    /// <summary>The locator's explanation when adb is missing.</summary>
    [ObservableProperty]
    private string? _adbProblem;

    /// <summary>True when <see cref="ResolvedAdbPath" /> is set.</summary>
    public bool IsAdbFound => ResolvedAdbPath is not null;

    /// <summary>The data folder (settings, catalog, logs, diagnostics), set by the app at startup.</summary>
    [ObservableProperty]
    private string? _dataFolderPath;

    /// <summary>The application version, set by the app at startup.</summary>
    [ObservableProperty]
    private string? _versionText;

    /// <summary>Loads the persisted settings into the editable properties.</summary>
    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var result = await _settingsStore.LoadAsync(cancellationToken);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return;
        }

        AdbPathOverride = result.Value.AdbPathOverride;
        DefaultOriginalVolume = result.Value.DefaultAudioMix.OriginalVolume.Value;
        DefaultAddedMusicVolume = result.Value.DefaultAudioMix.AddedMusicVolume.Value;
        DiscardExistingDraftOnEntry = result.Value.DiscardExistingDraftOnEntry;
    }

    /// <summary>Re-runs adb discovery (the app's own search order) and updates the status line.</summary>
    [RelayCommand]
    private void RefreshAdbStatus()
    {
        if (_adbLocator is null)
        {
            return;
        }

        var located = _adbLocator.Locate();
        ResolvedAdbPath = located.IsSuccess ? located.Value : null;
        AdbProblem = located.IsSuccess ? null : located.Error.Message;
    }

    /// <summary>Lets the user pick adb.exe for the override.</summary>
    [RelayCommand]
    private async Task BrowseAdbAsync(CancellationToken cancellationToken)
    {
        if (_filePicker is null)
        {
            return;
        }

        var path = await _filePicker.PickExecutableAsync(cancellationToken);
        if (path is not null)
        {
            AdbPathOverride = path;
        }
    }

    /// <summary>Opens the folder containing the resolved adb.exe.</summary>
    [RelayCommand]
    private void OpenAdbFolder()
    {
        if (ResolvedAdbPath is { } path && Path.GetDirectoryName(path) is { Length: > 0 } folder)
        {
            _shellLauncher?.OpenFolder(folder);
        }
    }

    /// <summary>Opens the data folder in the file explorer.</summary>
    [RelayCommand]
    private void OpenDataFolder()
    {
        if (DataFolderPath is { Length: > 0 } path)
        {
            _shellLauncher?.OpenFolder(path);
        }
    }

    /// <summary>Opens a documentation page in the browser.</summary>
    [RelayCommand]
    private void OpenLink(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            _shellLauncher?.OpenUrl(url);
        }
    }

    /// <summary>Resets the default mix fields to 100 / 30 (not saved until Save).</summary>
    [RelayCommand]
    private void ResetDefaultMix()
    {
        DefaultOriginalVolume = AudioMix.Default.OriginalVolume.Value;
        DefaultAddedMusicVolume = AudioMix.Default.AddedMusicVolume.Value;
    }

    [RelayCommand]
    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        Error = null;
        StatusMessage = null;
        if (DefaultOriginalVolume is < 0 or > 100 || DefaultAddedMusicVolume is < 0 or > 100)
        {
            Error = "Volume must be between 0 and 100.";
            return;
        }

        var loadResult = await _settingsStore.LoadAsync(cancellationToken);
        if (loadResult.IsFailure)
        {
            Error = loadResult.Error.Message;
            return;
        }

        var updated = loadResult.Value with
        {
            AdbPathOverride = string.IsNullOrWhiteSpace(AdbPathOverride) ? null : AdbPathOverride.Trim(),
            DefaultAudioMix = new AudioMix(new Percentage(DefaultOriginalVolume), new Percentage(DefaultAddedMusicVolume)),
            DiscardExistingDraftOnEntry = DiscardExistingDraftOnEntry,
        };

        var saveResult = await _settingsStore.SaveAsync(updated, cancellationToken);
        if (saveResult.IsFailure)
        {
            Error = saveResult.Error.Message;
            return;
        }

        StatusMessage = "Settings saved. Restart the app to apply a changed adb path or draft setting.";
    }
}
