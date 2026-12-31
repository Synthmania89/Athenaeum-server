using System.Reflection;
using System.Text.Json.Nodes;

namespace Athenaeum.Atlas;

/// <summary>
/// What the ready maps say, in every language of the interface: <c>ready/spoken.txt</c>, one text a line, English first, and nothing where it is said
/// as in English. A world keeps the words of the day it was taken, in the language of who took it: what others read is found here, whichever of
/// the languages it was written in. What somebody wrote themselves is not here, and is left as it is.
/// </summary>
public static class Spoken
{
    private static readonly Lazy<Dictionary<string, Names>> Rows = new(Read);

    private static Dictionary<string, Names> Read()
    {
        var all = new Dictionary<string, Names>(StringComparer.Ordinal); var known = new List<Names>();
        void Add(Names n) { known.Add(n); if (n.TryGetValue("en", out var en)) all.TryAdd(en, n); }
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("ready.spoken.txt")!) using (var r = new StreamReader(s))
        {
            var langs = r.ReadLine()!.Split('|');
            while (r.ReadLine() is { } line)
            {
                var c = line.Split('|'); if (c.Length != langs.Length || c[0].Length == 0) continue;
                var n = new Names(); for (var i = 0; i < c.Length; i++) n[langs[i]] = c[i].Length > 0 ? c[i] : c[0]; Add(n);
            }
        }
        // The names of the worlds and the few words about each are in the catalogue.
        foreach (var e in Catalogue.Built) foreach (var text in new[] { e.Name, e.Text }) if (Catalogue.All(text) is { Count: > 1 } n) Add(n);
        // English says which thing it is; any other language finds it too, unless two things are called the same there.
        foreach (var n in known) foreach (var v in n.Values) all.TryAdd(v, n);
        return all;
    }

    /// <summary>The same text in the other languages, with what the map already said of itself first. Null when there is nothing to add.</summary>
    public static Names? Of(string? text, Names? had = null)
    {
        if (string.IsNullOrEmpty(text)) return had;
        // A second line is a value (the star of a planet), the same everywhere.
        var cut = text.IndexOf('\n'); var first = cut < 0 ? text : text[..cut]; if (!Rows.Value.TryGetValue(first, out var row)) return had;
        var all = new Names(); var english = row["en"];
        // What is said as in English is left out where English is what the page falls back to: see called() in base.js.
        foreach (var (lang, said) in row) if (said != (lang is "en" or "fr" ? first : english)) all[lang] = cut < 0 ? said : said + text[cut..];
        foreach (var (lang, said) in had ?? []) all[lang] = said;
        return all.Count > 0 ? all : null;
    }

    /// <summary>A text that is known in English, in this language; in English when it is not known there.</summary>
    public static string In(string english, string lang) => Rows.Value.TryGetValue(english, out var row) && row.TryGetValue(lang, out var said) ? said : english;

    /// <summary>What a list tells of a world.</summary>
    public static World Head(World w) => w.Source == null ? w : w with { Names = Of(w.Name, w.Names), Texts = Of(w.Text, w.Texts), Sheets = [.. w.Sheets.Select(s => s with { Names = Of(s.Name, s.Names) })] };

    /// <summary>A world that came from the ready maps, as everybody reads it.</summary>
    public static World Whole(World w) => w.Source == null ? w : Head(w) with
    {
        Sheets = [.. w.Sheets.Select(s => s with
        {
            Names = Of(s.Name, s.Names), Places = [.. s.Places.Select(p => p with { Names = Of(p.Name, p.Names), Notes = Of(p.Note, p.Notes), Told = p.Told?.Select(Said).ToList() })],
            Lines = [.. s.Lines.Select(l => l with { Names = Of(l.Name, l.Names), Notes = Of(l.Note, l.Notes) })], People = [.. s.People.Select(p => p with { Names = Of(p.Name, p.Names), Facts = [.. p.Facts.Select(Said)] })],
            Ties = [.. s.Ties.Select(t => t with { Names = Of(t.Name, t.Names) })], Shapes = s.Shapes?.Select(x => x.Name == null ? x : x with { Names = Of(x.Name, x.Names) }).ToList(),
        })],
    };
    private static Fact Said(Fact f) => f with { Texts = Of(f.Text, f.Texts) };
}
