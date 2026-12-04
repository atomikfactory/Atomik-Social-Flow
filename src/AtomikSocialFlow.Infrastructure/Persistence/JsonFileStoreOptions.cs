using System.Text.Json;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>Configuration for a <see cref="JsonFileStore{T}" />.</summary>
public sealed class JsonFileStoreOptions<T>
{
    /// <summary>The schema version newly saved files are written at, and the version
    /// <see cref="Migrations" /> must reach for a loaded file to be usable.</summary>
    public required int CurrentSchemaVersion { get; init; }

    /// <summary>Ordered migrations applied to bring an older file up to <see cref="CurrentSchemaVersion" />.
    /// A migration whose <see cref="IJsonMigration.FromVersion" /> is needed but missing is treated
    /// as a corrupt file.</summary>
    public IReadOnlyList<IJsonMigration> Migrations { get; init; } = [];

    /// <summary>Produces the value returned when no file exists yet, or when the file is corrupt.</summary>
    public required Func<T> DefaultFactory { get; init; }

    /// <summary>Serializer options; defaults to <see cref="InfrastructureJsonOptions.Create" /> when omitted.</summary>
    public JsonSerializerOptions? SerializerOptions { get; init; }
}
