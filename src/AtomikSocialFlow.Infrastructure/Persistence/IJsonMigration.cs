using System.Text.Json.Nodes;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>One step in a <see cref="JsonFileStore{T}" /> migration chain: transforms the "data"
/// payload from schema version <see cref="FromVersion" /> to <c>FromVersion + 1</c>.</summary>
public interface IJsonMigration
{
    /// <summary>The schema version this migration accepts as input.</summary>
    int FromVersion { get; }

    /// <summary>Returns <paramref name="data" /> transformed to schema version
    /// <see cref="FromVersion" /> + 1. May mutate and return the same node.</summary>
    JsonNode Apply(JsonNode data);
}
