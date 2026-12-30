using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Companion;

/// <summary>What is kept: the choices of the administrator, and what was spent, month by month. Never a question, nor who asked it.</summary>
public class Purse
{
    public record Month(string Name) { public double Cost { get; set; } public long In { get; set; } public long Out { get; set; } public int Calls { get; set; } }
    private sealed record Book { public Mind Mind { get; init; } = new(); public List<Month> Months { get; init; } = []; public Dictionary<int, string> Agreed { get; init; } = []; }

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _file; private readonly Lock _gate = new(); private Book _book = new(); private double _held; private readonly Dictionary<int, (DateOnly Day, int N)> _days = [];
    public string Folder { get; }
    public Purse(IPluginStorage storage)
    {
        Folder = storage.Folder(CompanionPlugin.PluginId); _file = Path.Combine(Folder, "companion.json");
        try { if (File.Exists(_file)) _book = JsonSerializer.Deserialize<Book>(File.ReadAllBytes(_file), Options) ?? new(); } catch (Exception ex) when (ex is JsonException or IOException) { }
    }
    private void Save() { File.WriteAllBytes(_file + ".part", JsonSerializer.SerializeToUtf8Bytes(_book, Options)); File.Move(_file + ".part", _file, true); }

    public Mind Mind { get { lock (_gate) return _book.Mind; } set { lock (_gate) { _book = _book with { Mind = value }; Save(); } } }
    public IReadOnlyList<Month> Months { get { lock (_gate) return [.. _book.Months.Select(m => m with { })]; } }
    private static string Now => DateTime.UtcNow.ToString("yyyy-MM");
    private Month This() { var m = _book.Months.LastOrDefault(); if (m?.Name != Now) { m = new Month(Now); _book.Months.Add(m); if (_book.Months.Count > 24) _book.Months.RemoveAt(0); } return m; }
    public double Spent { get { lock (_gate) return _book.Months.LastOrDefault() is { } m && m.Name == Now ? m.Cost : 0; } }

    /// <summary>The words of a book leave the house only for somebody who said yes, to this service and to no other.</summary>
    public bool Agreed(int user) { lock (_gate) return _book.Mind.Home || _book.Agreed.GetValueOrDefault(user) == _book.Mind.Host; }
    public void Agree(int user) { lock (_gate) { _book.Agreed[user] = _book.Mind.Host; Save(); } }

    public static double Cost(Mind m, long read, long written) => (read * m.In + written * m.Out) / 1_000_000;

    /// <summary>Before a request: is there enough left for the most that it can cost? That much is held until it is known. <paramref name="user"/>: counts as one of their day.</summary>
    public IDisposable Hold(Mind m, int tokens, int most, int? user)
    {
        lock (_gate)
        {
            if (user is { } id && m.PerDay > 0) { var today = DateOnly.FromDateTime(DateTime.UtcNow); var (day, n) = _days.GetValueOrDefault(id); if (day != today) n = 0; if (n >= m.PerDay) throw new MindException("C'est tout pour aujourd'hui : la suite demain."); _days[id] = (today, n + 1); }
            if (!m.Home && m.Limit > 0)
            {
                if (!m.Priced) throw new MindException("Il manque le prix du modèle : sans lui, la limite du mois ne peut pas compter.");
                var cost = Cost(m, tokens, most); if (Spent + _held + cost > m.Limit) throw new MindException("La limite de dépense du mois est atteinte."); _held += cost; return new Held(() => { lock (_gate) _held = Math.Max(0, _held - cost); });
            }
            return new Held(() => { });
        }
    }
    public void Paid(Mind m, Took t) { if (t.In == 0 && t.Out == 0) return; lock (_gate) { var now = This(); now.In += t.In; now.Out += t.Out; now.Calls++; now.Cost += Cost(m, t.In, t.Out); Save(); } }
    private sealed class Held(Action end) : IDisposable { private Action? _end = end; public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke(); }
}
