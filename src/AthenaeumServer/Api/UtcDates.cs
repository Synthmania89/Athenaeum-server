using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AthenaeumServer.Api;

/// <summary>
/// Every date of the server is in universal time, but SQLite gives them back without saying so, and a browser takes a date without a zone
/// for a local one: five hours off in New York. They are all sent with their "Z".
/// </summary>
public class UtcDates : JsonConverter<DateTime>
{
    public override DateTime Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        DateTime.Parse(reader.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal);

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
