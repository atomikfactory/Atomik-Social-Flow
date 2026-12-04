using AtomikSocialFlow.Application;
using AtomikSocialFlow.Domain;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>The persisted shape of an audio mix: raw, unvalidated ints so an out-of-range value can
/// be caught and defaulted field-by-field instead of failing the whole settings file
/// (<see cref="Percentage" />'s constructor would otherwise throw during deserialization).</summary>
internal sealed record SettingsAudioMixData(int? OriginalVolume, int? AddedMusicVolume);

internal sealed record SettingsData(
    string? AdbPathOverride,
    SettingsAudioMixData? DefaultAudioMix,
    string? LastDeviceSerial,
    IReadOnlyDictionary<Platform, VideoConstraints>? ValidationOverrides,
    bool? DiscardExistingDraftOnEntry = null,
    IReadOnlyList<Platform>? LastPlatforms = null,
    RunFinish? LastFinish = null);

/// <summary>A <see cref="ISettingsStore" /> backed by a single JSON file (<c>settings.json</c>).
/// Missing fields (including a missing file) fall back to <see cref="AppSettings.CreateDefault" />;
/// an out-of-range persisted audio mix is replaced with the default mix and a warning is logged,
/// without discarding the rest of the file.</summary>
public sealed class JsonSettingsStore : ISettingsStore
{
    private readonly JsonFileStore<SettingsData> _store;
    private readonly ILogger<JsonSettingsStore> _logger;

    /// <summary>Creates a settings store backed by <paramref name="filePath" />.</summary>
    public JsonSettingsStore(string filePath, IClock clock, ILogger<JsonSettingsStore> logger)
    {
        _logger = logger;
        _store = new JsonFileStore<SettingsData>(filePath, clock, logger, new JsonFileStoreOptions<SettingsData>
        {
            CurrentSchemaVersion = 1,
            DefaultFactory = () => new SettingsData(null, null, null, null),
        });
    }

    /// <inheritdoc />
    public async Task<Result<AppSettings>> LoadAsync(CancellationToken cancellationToken)
    {
        var data = await _store.LoadAsync(cancellationToken).ConfigureAwait(false);
        var defaults = AppSettings.CreateDefault();

        var mix = ResolveAudioMix(data.DefaultAudioMix, defaults.DefaultAudioMix);

        var settings = new AppSettings(
            data.AdbPathOverride ?? defaults.AdbPathOverride,
            mix,
            data.LastDeviceSerial ?? defaults.LastDeviceSerial,
            data.ValidationOverrides ?? defaults.ValidationOverrides,
            data.DiscardExistingDraftOnEntry ?? defaults.DiscardExistingDraftOnEntry,
            data.LastPlatforms ?? defaults.LastPlatforms,
            data.LastFinish ?? defaults.LastFinish);

        return Result<AppSettings>.Success(settings);
    }

    /// <inheritdoc />
    public async Task<Result> SaveAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);

        var data = new SettingsData(
            settings.AdbPathOverride,
            new SettingsAudioMixData(settings.DefaultAudioMix.OriginalVolume.Value, settings.DefaultAudioMix.AddedMusicVolume.Value),
            settings.LastDeviceSerial,
            settings.ValidationOverrides.Count > 0 ? settings.ValidationOverrides : null,
            settings.DiscardExistingDraftOnEntry,
            settings.LastPlatforms,
            settings.LastFinish);

        try
        {
            await _store.SaveAsync(data, cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }
        catch (IOException ex)
        {
            return new Error("Settings.SaveFailed", ex.Message);
        }
    }

    private AudioMix ResolveAudioMix(SettingsAudioMixData? data, AudioMix fallback)
    {
        if (data is { OriginalVolume: { } original, AddedMusicVolume: { } added }
            && original is >= Percentage.MinValue and <= Percentage.MaxValue
            && added is >= Percentage.MinValue and <= Percentage.MaxValue)
        {
            return new AudioMix(new Percentage(original), new Percentage(added));
        }

        if (data is not null)
        {
            _logger.LogWarning(
                "Settings file contains an invalid audio mix ({Original}/{Added}); using the default {DefaultOriginal}/{DefaultAdded}.",
                data.OriginalVolume, data.AddedMusicVolume, fallback.OriginalVolume.Value, fallback.AddedMusicVolume.Value);
        }

        return fallback;
    }
}
