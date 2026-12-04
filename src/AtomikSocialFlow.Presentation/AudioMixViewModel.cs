using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AtomikSocialFlow.Presentation;

/// <summary>Backs the Original audio / Added music volume inputs (AC-A1): defaults from settings
/// (100/30), rejects values outside 0..100, and persists a new default via
/// <see cref="ConfigureAudioUseCase" />.</summary>
public sealed partial class AudioMixViewModel : ObservableObject
{
    private readonly ConfigureAudioUseCase _configureAudio;
    private readonly ISettingsStore _settingsStore;

    /// <summary>Creates the view model.</summary>
    public AudioMixViewModel(ConfigureAudioUseCase configureAudio, ISettingsStore settingsStore)
    {
        _configureAudio = configureAudio;
        _settingsStore = settingsStore;
    }

    [ObservableProperty]
    private int _originalVolume = AudioMix.Default.OriginalVolume.Value;

    [ObservableProperty]
    private int _addedMusicVolume = AudioMix.Default.AddedMusicVolume.Value;

    [ObservableProperty]
    private string? _error;

    /// <summary>True when both volumes are within 0..100.</summary>
    public bool IsValid => OriginalVolume is >= 0 and <= 100 && AddedMusicVolume is >= 0 and <= 100;

    partial void OnOriginalVolumeChanged(int value) => OnPropertyChanged(nameof(IsValid));

    partial void OnAddedMusicVolumeChanged(int value) => OnPropertyChanged(nameof(IsValid));

    /// <summary>True when the mix is the built-in default (100 / 30).</summary>
    public bool IsDefault =>
        OriginalVolume == AudioMix.Default.OriginalVolume.Value && AddedMusicVolume == AudioMix.Default.AddedMusicVolume.Value;

    /// <summary>Puts the sliders back to the built-in default mix.</summary>
    [RelayCommand]
    private void ResetToDefault()
    {
        OriginalVolume = AudioMix.Default.OriginalVolume.Value;
        AddedMusicVolume = AudioMix.Default.AddedMusicVolume.Value;
        OnPropertyChanged(nameof(IsDefault));
    }

    /// <summary>Loads the user's saved default mix, if any.</summary>
    public async Task LoadDefaultsAsync(CancellationToken cancellationToken = default)
    {
        var result = await _settingsStore.LoadAsync(cancellationToken);
        if (result.IsFailure)
        {
            return;
        }

        OriginalVolume = result.Value.DefaultAudioMix.OriginalVolume.Value;
        AddedMusicVolume = result.Value.DefaultAudioMix.AddedMusicVolume.Value;
    }

    /// <summary>Validates and persists the current values as the new default mix.</summary>
    public async Task<bool> SaveAsync(CancellationToken cancellationToken = default)
    {
        Error = null;
        if (!IsValid)
        {
            Error = "Volume must be between 0 and 100.";
            return false;
        }

        var result = await _configureAudio.ExecuteAsync(
            new Percentage(OriginalVolume), new Percentage(AddedMusicVolume), cancellationToken);
        if (result.IsFailure)
        {
            Error = result.Error.Message;
            return false;
        }

        return true;
    }

    /// <summary>Builds an <see cref="AudioMix" /> from the current values. Throws if
    /// <see cref="IsValid" /> is false; callers should check that first.</summary>
    public AudioMix ToAudioMix() => new(new Percentage(OriginalVolume), new Percentage(AddedMusicVolume));
}
