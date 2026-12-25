using System.Text.Json;
using Athenaeum.Plugins;

namespace Athenaeum.Enhanced;

/// <summary>
/// The themes that come on top of those of the server: soft ones in a light and a dark version, light, dark, vivid, and of several colours.
/// They are written in web/themes.json, one a line; an administrator turns a whole shelf of them off in the settings.
/// </summary>
public class EnhancedThemes(IPluginSettings settings) : IThemeSource
{
    private static readonly IReadOnlyList<InterfaceTheme> All = Read();

    public IReadOnlyList<InterfaceTheme> Themes => All.Where(x => settings.Get(EnhancedPlugin.PluginId, $"themes.{x.Group}") != "false").ToList();

    private static List<InterfaceTheme> Read()
    {
        using var file = typeof(EnhancedThemes).Assembly.GetManifestResourceStream("themes.json")!;
        return JsonSerializer.Deserialize<List<InterfaceTheme>>(file, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }
}
