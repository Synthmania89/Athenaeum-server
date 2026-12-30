using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Enhanced;

/// <summary>
/// Simple logos: six drawings and ten mixes of colours, that go together as one likes. They are written in web/logos.json. The letters of the name are
/// outlines of Outfit, Literata, Baloo 2, Cinzel, Uncial Antiqua, Alfa Slab One and Lilita One (SIL Open Font License).
/// </summary>
public class EnhancedLogos : ILogoSource
{
    internal sealed record Letters(double Width, string Path);
    internal sealed record Drawing(string Id, string Name, Dictionary<string, string> Names, string Letters, string? Mark = null, string? Mix = null);
    internal sealed record Mix(string Id, string Name, Dictionary<string, string> Names, List<string> Colours);
    internal sealed record Group(string Name, Dictionary<string, string> Names, List<Drawing> Drawings);
    internal sealed record Written(string Name, Dictionary<string, string> Names, Dictionary<string, Letters> Letters, List<Drawing> Drawings, List<Mix> Mixes, Group Mascots);

    internal static readonly Written File = Read();
    internal static LogoDrawing Draw(Drawing d, string mark) => new(d.Id, d.Name, mark, File.Letters[d.Letters].Path, File.Letters[d.Letters].Width) { Names = d.Names, Mix = d.Mix };
    internal static readonly IReadOnlyList<LogoMix> All = File.Mixes.Select(m => new LogoMix(m.Id, m.Name, m.Colours) { Names = m.Names }).ToList();

    public string Name => File.Name;
    public IReadOnlyDictionary<string, string>? Names => File.Names;
    public IReadOnlyList<LogoDrawing> Drawings { get; } = File.Drawings.Select(d => Draw(d, d.Mark!)).ToList();
    public IReadOnlyList<LogoMix> Mixes => All;

    private static Written Read()
    {
        using var file = typeof(EnhancedLogos).Assembly.GetManifestResourceStream("logos.json")!;
        return JsonSerializer.Deserialize<Written>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}

/// <summary>
/// The mascots: our owl in stained glass, in each of the worlds that a library holds. The pictures are in logos/, drawn by deploy/tools/logo/mascots.js; the name takes the
/// colours that people choose.
/// </summary>
public class EnhancedMascots : ILogoSource
{
    public string Name => EnhancedLogos.File.Mascots.Name;
    public IReadOnlyDictionary<string, string>? Names => EnhancedLogos.File.Mascots.Names;
    public IReadOnlyList<LogoDrawing> Drawings { get; } = EnhancedLogos.File.Mascots.Drawings.Select(d => EnhancedLogos.Draw(d, $"api/plugins/enhanced/logos/{d.Id}.webp?v={Asset.Version}")).ToList();
    public IReadOnlyList<LogoMix> Mixes => EnhancedLogos.All;

    /// <summary>One of the pictures, or null.</summary>
    public static byte[]? Picture(string id)
    {
        if (!EnhancedLogos.File.Mascots.Drawings.Any(d => d.Id == id)) return null;
        using var file = typeof(EnhancedMascots).Assembly.GetManifestResourceStream($"logos/{id}.webp"); if (file == null) return null;
        using var all = new MemoryStream(); file.CopyTo(all); return all.ToArray();
    }
}
