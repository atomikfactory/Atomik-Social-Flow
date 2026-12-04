using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using AtomikSocialFlow.Application;
using Microsoft.Extensions.Logging;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>
/// A generic JSON file store: reads and writes <typeparamref name="T" /> wrapped in a
/// <c>{ "schemaVersion": n, "data": {...} }</c> envelope, with atomic writes (temp file + rename),
/// a migration pipeline for older schema versions, and tolerant handling of a corrupt file (backed
/// up, then treated as absent).
/// </summary>
public sealed class JsonFileStore<T>
{
    private readonly IClock _clock;
    private readonly ILogger _logger;
    private readonly JsonFileStoreOptions<T> _options;
    private readonly JsonSerializerOptions _serializerOptions;

    /// <summary>Creates a store backed by <paramref name="filePath" />.</summary>
    public JsonFileStore(string filePath, IClock clock, ILogger logger, JsonFileStoreOptions<T> options)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(options);

        FilePath = filePath;
        _clock = clock;
        _logger = logger;
        _options = options;
        _serializerOptions = options.SerializerOptions ?? InfrastructureJsonOptions.Create();
    }

    /// <summary>The file this store reads and writes.</summary>
    public string FilePath { get; }

    /// <summary>Loads the current value, or <see cref="JsonFileStoreOptions{T}.DefaultFactory" />'s
    /// result when no file exists, the file cannot be parsed, no migration path reaches the current
    /// schema version, or the payload fails to deserialize. Never throws for a corrupt file: it is
    /// backed up to <c>&lt;file&gt;.bak-&lt;yyyyMMddHHmmss&gt;</c> and a warning is logged.</summary>
    public async Task<T> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath))
        {
            return _options.DefaultFactory();
        }

        string text;
        try
        {
            text = await File.ReadAllTextAsync(FilePath, cancellationToken).ConfigureAwait(false);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to read {FilePath}; using defaults.", FilePath);
            return _options.DefaultFactory();
        }

        JsonNode? envelope;
        try
        {
            envelope = JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            envelope = null;
        }

        if (envelope is not JsonObject root
            || root["schemaVersion"] is not JsonValue versionValue
            || !versionValue.TryGetValue(out int version)
            || root["data"] is not JsonNode dataNode)
        {
            return BackupAndReturnDefault(text, "the file is not a valid schemaVersion/data envelope");
        }

        var migrated = dataNode;
        var currentVersion = version;
        while (currentVersion < _options.CurrentSchemaVersion)
        {
            var migration = _options.Migrations.FirstOrDefault(m => m.FromVersion == currentVersion);
            if (migration is null)
            {
                return BackupAndReturnDefault(
                    text,
                    string.Create(
                        CultureInfo.InvariantCulture,
                        $"no migration from schema version {currentVersion} to {currentVersion + 1} is registered"));
            }

            try
            {
                migrated = migration.Apply(migrated);
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
            {
                return BackupAndReturnDefault(
                    text,
                    string.Create(CultureInfo.InvariantCulture, $"migration from schema version {currentVersion} threw: {ex.Message}"));
            }

            currentVersion++;
        }

        try
        {
            var value = migrated.Deserialize<T>(_serializerOptions);
            return value is null
                ? BackupAndReturnDefault(text, "the data payload deserialized to null")
                : value;
        }
        catch (JsonException ex)
        {
            return BackupAndReturnDefault(
                text, string.Create(CultureInfo.InvariantCulture, $"the data payload failed to deserialize: {ex.Message}"));
        }
    }

    /// <summary>Writes <paramref name="value" /> atomically: a temp file is written in the same
    /// directory, then renamed over <see cref="FilePath" />, so a reader never observes a partial
    /// file and no temp file is left behind.</summary>
    public async Task SaveAsync(T value, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var envelope = new JsonObject
        {
            ["schemaVersion"] = _options.CurrentSchemaVersion,
            ["data"] = JsonSerializer.SerializeToNode(value, _serializerOptions),
        };

        var json = envelope.ToJsonString(_serializerOptions);
        var tempPath = Path.Combine(
            string.IsNullOrEmpty(directory) ? "." : directory,
            string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(FilePath)}.tmp-{Guid.NewGuid():N}"));

        await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);
        File.Move(tempPath, FilePath, overwrite: true);
    }

    /// <summary>Deletes the backing file, if any.</summary>
    public void Delete()
    {
        if (File.Exists(FilePath))
        {
            File.Delete(FilePath);
        }
    }

    private T BackupAndReturnDefault(string originalText, string reason)
    {
        var backupPath = string.Create(
            CultureInfo.InvariantCulture, $"{FilePath}.bak-{_clock.UtcNow:yyyyMMddHHmmss}");

        try
        {
            File.WriteAllText(backupPath, originalText);
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "Failed to write corrupt-file backup {BackupPath}.", backupPath);
        }

        _logger.LogWarning(
            "{FilePath} is corrupt ({Reason}); backed up to {BackupPath} and defaults will be used.",
            FilePath, reason, backupPath);

        return _options.DefaultFactory();
    }
}
