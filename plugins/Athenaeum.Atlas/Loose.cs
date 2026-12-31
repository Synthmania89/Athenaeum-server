using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;

namespace Athenaeum.Atlas;

/// <summary>
/// Reads what other people write their maps in: a table with commas, and the lists that stand in the script of a page. Nothing of a script is run: only the
/// words, the numbers and the lists are read, and what is more than that counts as nothing.
/// </summary>
internal static class Loose
{
    // ---------------------------------------------------------------- a table

    /// <summary>The lines of a table, each by the names of its first line.</summary>
    public static List<Dictionary<string, string>> Table(string text, int most = 20_000)
    {
        var rows = Rows(text, most + 1); if (rows.Count == 0) return [];
        var names = rows[0].Select(n => n.Trim().TrimStart('\uFEFF').ToLowerInvariant()).ToList();
        return [.. rows.Skip(1).Where(r => r.Any(c => c.Length > 0)).Select(r => { var one = new Dictionary<string, string>(); for (var i = 0; i < names.Count; i++) one[names[i]] = i < r.Count ? r[i].Trim() : ""; return one; })];
    }
    private static List<List<string>> Rows(string text, int most)
    {
        // A comma, a semicolon or a tab: the one that the first line has most of.
        var end = text.IndexOf('\n'); var first = end < 0 ? text : text[..end]; var cut = new[] { ',', ';', '\t' }.MaxBy(c => first.Count(x => x == c));
        var rows = new List<List<string>>(); var row = new List<string>(); var cell = new StringBuilder(); var quoted = false;
        for (var i = 0; i < text.Length && rows.Count < most; i++)
        {
            var c = text[i];
            if (quoted) { if (c != '"') cell.Append(c); else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == cut) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add(row); row = []; }
            else if (c != '\r') cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
        return rows;
    }
    public static double Number(string? s, double or = 0) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && double.IsFinite(v) ? v : or;

    // ---------------------------------------------------------------- the lists of a script

    /// <summary>The list or the object that a script gives to this name: <c>const PLACES = [ { id: 'a', … }, … ]</c>. Null when there is none.</summary>
    public static JsonNode? Named(string script, string name)
    {
        for (var at = script.IndexOf(name, StringComparison.Ordinal); at >= 0; at = script.IndexOf(name, at + 1, StringComparison.Ordinal))
        {
            var i = at + name.Length; if (at > 0 && (char.IsLetterOrDigit(script[at - 1]) || script[at - 1] is '_' or '$' or '.')) continue;
            while (i < script.Length && char.IsWhiteSpace(script[i])) i++;
            if (i >= script.Length || script[i] != '=' || i + 1 < script.Length && script[i + 1] is '=' or '>') continue;
            i++; while (i < script.Length && char.IsWhiteSpace(script[i])) i++;
            if (i < script.Length && script[i] is '[' or '{') return new Reader(script, i).Value(0);
        }
        return null;
    }
    public static string? Text(this JsonNode? n, string name) => n is JsonObject o && o.TryGetPropertyValue(name, out var v) && v is JsonValue t && t.TryGetValue<string>(out var s) ? s : null;
    public static double? Value(this JsonNode? n, string name) => n is JsonObject o && o.TryGetPropertyValue(name, out var v) && v is JsonValue t && t.TryGetValue<double>(out var d) ? d : null;
    public static JsonArray List(this JsonNode? n, string name) => n is JsonObject o && o.TryGetPropertyValue(name, out var v) && v is JsonArray a ? a : [];

    private sealed class Reader(string s, int at)
    {
        private int _i = at;
        private void Skip()
        {
            while (_i < s.Length)
            {
                if (char.IsWhiteSpace(s[_i])) _i++;
                else if (s[_i] == '/' && _i + 1 < s.Length && s[_i + 1] == '/') { while (_i < s.Length && s[_i] != '\n') _i++; }
                else if (s[_i] == '/' && _i + 1 < s.Length && s[_i + 1] == '*') { var e = s.IndexOf("*/", _i + 2, StringComparison.Ordinal); _i = e < 0 ? s.Length : e + 2; }
                else return;
            }
        }
        public JsonNode? Value(int depth)
        {
            Skip(); if (_i >= s.Length || depth > 40) { _i = s.Length; return null; }
            JsonNode? v = null; var c = s[_i]; var from = _i;
            if (c is '"' or '\'' or '`') v = JsonValue.Create(Quoted());
            else if (c == '[')
            {
                _i++; var a = new JsonArray();
                while (true) { Skip(); if (_i >= s.Length) return a; if (s[_i] == ']') { _i++; break; } if (s[_i] == ',') { _i++; continue; } var was = _i; a.Add(Value(depth + 1)); if (_i == was) _i++; }
                v = a;
            }
            else if (c == '{')
            {
                _i++; var o = new JsonObject();
                while (true)
                {
                    Skip(); if (_i >= s.Length) return o; if (s[_i] == '}') { _i++; break; } if (s[_i] == ',') { _i++; continue; }
                    var was = _i; var key = s[_i] is '"' or '\'' ? Quoted() : Word(); Skip();
                    if (_i < s.Length && s[_i] == ':') { _i++; o[key] = Value(depth + 1); } else Pass();
                    if (_i == was) _i++;
                }
                v = o;
            }
            else if (char.IsAsciiDigit(c) || c is '-' or '+' or '.')
            {
                _i++; while (_i < s.Length && (char.IsAsciiLetterOrDigit(s[_i]) || s[_i] is '.' or '_' || s[_i] is '-' or '+' && s[_i - 1] is 'e' or 'E')) _i++;
                var n = s[from.._i].Replace("_", ""); v = n.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? long.TryParse(n.AsSpan(2), NumberStyles.HexNumber, null, out var hex) ? JsonValue.Create((double)hex) : null : JsonValue.Create(Number(n));
            }
            else v = Word() switch { "true" => JsonValue.Create(true), "false" => JsonValue.Create(false), _ => null };
            // Only a value that stands alone is taken: a sum, a call or a name that means something else is nothing here.
            Skip(); if (_i < s.Length && s[_i] is not (',' or ']' or '}' or ';') && depth > 0) { Pass(); return null; }
            return v;
        }
        private string Word() { var a = _i; while (_i < s.Length && (char.IsLetterOrDigit(s[_i]) || s[_i] is '_' or '$')) _i++; return s[a.._i]; }
        private string Quoted()
        {
            var q = s[_i++]; var b = new StringBuilder();
            for (; _i < s.Length && s[_i] != q; _i++)
            {
                if (s[_i] != '\\' || _i + 1 >= s.Length) { b.Append(s[_i]); continue; }
                var c = s[++_i];
                if (c == 'u' && _i + 4 < s.Length && int.TryParse(s.AsSpan(_i + 1, 4), NumberStyles.HexNumber, null, out var u)) { b.Append((char)u); _i += 4; }
                else if (c == 'n') b.Append('\n'); else if (c == 't') b.Append(' '); else if (c is not ('\r' or '\n')) b.Append(c);
            }
            _i++; return b.ToString();
        }
        /// <summary>To the end of what is not understood.</summary>
        private void Pass()
        {
            for (var deep = 0; _i < s.Length; _i++)
            {
                var c = s[_i]; if (c is '"' or '\'' or '`') { Quoted(); _i--; continue; }
                if (c is '(' or '[' or '{') deep++; else if (c is ')' or ']' or '}') { if (deep-- == 0) return; } else if (c == ',' && deep == 0) return;
            }
        }
    }
}
