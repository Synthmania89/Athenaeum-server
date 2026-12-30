using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Enhanced;

/// <summary>
/// Simple logos: six drawings and nine mixes of colours, that go together as one likes. They are written in web/logos.json. The letters of the name are
/// outlines of Outfit, Literata and Baloo 2 (SIL Open Font License).
/// </summary>
public class EnhancedLogos : ILogoSource
{
    private sealed record Letters(double Width, string Path);
    private sealed record Drawing(string Id, string Name, Dictionary<string, string> Names, string Letters, string Mark);
    private sealed record Mix(string Id, string Name, Dictionary<string, string> Names, List<string> Colours);
    private sealed record Written(string Name, Dictionary<string, string> Names, Dictionary<string, Letters> Letters, List<Drawing> Drawings, List<Mix> Mixes);

    private static readonly Written File = Read();

    public string Name => File.Name;
    public IReadOnlyDictionary<string, string>? Names => File.Names;
    public IReadOnlyList<LogoDrawing> Drawings { get; } = File.Drawings.Select(d => new LogoDrawing(d.Id, d.Name, d.Mark, File.Letters[d.Letters].Path, File.Letters[d.Letters].Width) { Names = d.Names }).ToList();
    public IReadOnlyList<LogoMix> Mixes { get; } = File.Mixes.Select(m => new LogoMix(m.Id, m.Name, m.Colours) { Names = m.Names }).ToList();

    private static Written Read()
    {
        using var file = typeof(EnhancedLogos).Assembly.GetManifestResourceStream("logos.json")!;
        return JsonSerializer.Deserialize<Written>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}
