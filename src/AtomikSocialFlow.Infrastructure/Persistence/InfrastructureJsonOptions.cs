using System.Text.Json;
using System.Text.Json.Serialization;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>The <see cref="JsonSerializerOptions" /> shared by every JSON-backed store: camelCase
/// property names, indented output for readable/diffable files, enums serialized as their names,
/// and the domain converters that plain reflection cannot handle (see
/// <see cref="AspectRatioJsonConverter" />).</summary>
internal static class InfrastructureJsonOptions
{
    /// <summary>Creates a fresh, mutable options instance (callers may add converters before use).</summary>
    public static JsonSerializerOptions Create() => new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(), new AspectRatioJsonConverter() },
    };
}
