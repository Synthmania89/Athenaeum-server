using Athenaeum.Plugins;

namespace BlankPlugin;

/// <summary>Themes, in My profile › Theme. Turned off until you take away the // in front of it in Plugin.cs, in ConfigureServices.</summary>
public class Themes : IThemeSource
{
    IReadOnlyList<InterfaceTheme> IThemeSource.Themes =>
    [
        // A page colour, a text colour and an accent: the server works out the rest. The id never changes: people chose it.
        // new("blank-plugin-dusk", "Dusk", Background: "#1a1626", Text: "#efeaf7", Accent: "#f0a35e") { Group = "dark" },
    ];
}
