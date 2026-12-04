using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Application;

/// <summary>Builds an <see cref="AudioMix" /> and persists it as the user's default for future runs.</summary>
public sealed class ConfigureAudioUseCase(ISettingsStore settingsStore)
{
    private readonly ISettingsStore _settingsStore = settingsStore;

    /// <summary>Builds a mix from <paramref name="originalVolume" />/<paramref name="addedMusicVolume" /> and saves it as default.</summary>
    public async Task<Result<AudioMix>> ExecuteAsync(Percentage originalVolume, Percentage addedMusicVolume, CancellationToken cancellationToken)
    {
        var mix = new AudioMix(originalVolume, addedMusicVolume);

        var settingsResult = await _settingsStore.LoadAsync(cancellationToken).ConfigureAwait(false);
        if (settingsResult.IsFailure)
        {
            return settingsResult.Error;
        }

        var updated = settingsResult.Value with { DefaultAudioMix = mix };
        var saveResult = await _settingsStore.SaveAsync(updated, cancellationToken).ConfigureAwait(false);
        return saveResult.IsFailure ? saveResult.Error : mix;
    }
}
