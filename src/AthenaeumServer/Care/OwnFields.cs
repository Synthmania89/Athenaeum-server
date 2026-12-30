using System.Text.Json;
using AthenaeumServer.Data;

namespace AthenaeumServer.Care;

/// <summary>A field that an administrator made: "Lent to", "Shelf", "Signed". Type: "text", "number", "date", "yes" or "choice".</summary>
public record OwnField(string Key, string Name, string Type, List<string>? Choices = null, List<LibraryKind>? Kinds = null);

/// <summary>The fields of the house: made in the settings, filled on the page of a book, used in filters and in lists.</summary>
public static class OwnFields
{
    public const string Setting = "fields.custom";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) } };
    public static List<OwnField> Read(string? json)
    {
        try { return [.. (JsonSerializer.Deserialize<List<OwnField>>(json ?? "[]", Web) ?? []).Where(f => Good(f.Key) && f.Name is { Length: > 0 and <= 60 }).Take(20)]; } catch (JsonException) { return []; }
    }
    public static string Write(IEnumerable<OwnField> fields) => JsonSerializer.Serialize(fields, Web);
    public static bool Good(string? key) => key is { Length: > 0 and <= 24 } && key.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9');

    public static Dictionary<string, string> Of(string? json) { try { return string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(json, Web) ?? []; } catch (JsonException) { return []; } }
    /// <summary>The values after a change; null when none is left. What is not one of the fields is not kept.</summary>
    public static string? With(string? json, Dictionary<string, string?> change, List<OwnField> fields)
    {
        var now = Of(json);
        foreach (var (k, v) in change)
        {
            if (fields.Find(f => f.Key == k) is not { } f) continue;
            var t = v?.Trim() ?? ""; t = t.Length > 400 ? t[..400] : t;
            var ok = f.Type switch { "number" => double.TryParse(t, System.Globalization.CultureInfo.InvariantCulture, out _), "date" => DateOnly.TryParseExact(t, "yyyy-MM-dd", out _), "yes" => t == "yes", "choice" => f.Choices?.Contains(t) == true, _ => t.Length > 0 };
            if (ok) now[k] = t; else now.Remove(k);
        }
        return now.Count == 0 ? null : JsonSerializer.Serialize(now, Web);
    }
}
