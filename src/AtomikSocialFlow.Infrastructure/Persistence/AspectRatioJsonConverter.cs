using System.Text.Json;
using System.Text.Json.Serialization;
using AtomikSocialFlow.Domain;

namespace AtomikSocialFlow.Infrastructure.Persistence;

/// <summary>
/// <see cref="AspectRatio" /> only exposes a private constructor and a validating static factory
/// (<see cref="AspectRatio.FromDimensions" />), so the default reflection-based deserializer cannot
/// build one (it would silently produce a zeroed default instance instead of throwing). This
/// converter reads/writes <c>{ "width": w, "height": h }</c> and always goes through
/// <see cref="AspectRatio.FromDimensions" /> on read.
/// </summary>
internal sealed class AspectRatioJsonConverter : JsonConverter<AspectRatio>
{
    public override AspectRatio Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var width = root.GetProperty("width").GetInt32();
        var height = root.GetProperty("height").GetInt32();
        return AspectRatio.FromDimensions(width, height);
    }

    public override void Write(Utf8JsonWriter writer, AspectRatio value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStartObject();
        writer.WriteNumber("width", value.Width);
        writer.WriteNumber("height", value.Height);
        writer.WriteEndObject();
    }
}
