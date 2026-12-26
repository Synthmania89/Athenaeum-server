using System.Security.Claims;
using Athenaeum.Plugins;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BlankPlugin;

/// <summary>
/// The heart of the plugin: who it is, its settings, its classes and its addresses. Everything is blank and it runs as it is:
/// fill in what you need, delete the rest. The guide: https://github.com/Synthmania89/Athenaeum-server/blob/main/docs/plugins.md
/// </summary>
public class Plugin : IPlugin
{
    // ---------------------------------------------------------------- who it is

    /// <summary>Its id, for life: the same as "guid" in plugin.json. `make.cs name` writes both. Never copy the one of another plugin.</summary>
    public static readonly Guid PluginId = Guid.Parse("00000000-0000-0000-0000-000000000000");

    public Guid Id => PluginId;
    public string Name => "Blank Plugin";
    public string Description => "What it does, in a sentence or two.";
    public Version Version => typeof(Plugin).Assembly.GetName().Version!;   // <Version> of the .csproj

    // ---------------------------------------------------------------- its settings

    /// <summary>
    /// A form in Administration › Plugins. The server draws it and keeps the answers. Read one with
    /// <c>settings.Get(PluginId, "key")</c>: always a text, "true" or "false" for a Bool.
    /// </summary>
    public IReadOnlyList<PluginSetting> Settings =>
    [
        // new("greeting", "What to say", SettingType.Text, "Hello"),
        // new("key", "API key", SettingType.Password, null, "Where to find it."),
        // new("howMany", "How many", SettingType.Number, "10"),
        // new("on", "Turned on", SettingType.Bool, "true"),
        // new("colour", "Colour", SettingType.Select, "Gold", null, ["Gold", "Violet"]),
        // new("words", "One word per line", SettingType.TextArea),
    ];

    // ---------------------------------------------------------------- its files in the browser

    /// <summary>Loaded once somebody is signed in. The version in the address makes browsers take the new file.</summary>
    public IReadOnlyList<ClientAsset> ClientAssets =>
    [
        new("js", $"api/plugins/blank-plugin/blank-plugin.js?v={Version}"),
        new("css", $"api/plugins/blank-plugin/blank-plugin.css?v={Version}"),
    ];

    // ---------------------------------------------------------------- its classes

    /// <summary>Your own classes. The server gives them what they ask for in their constructor. Take away the // of what you fill in.</summary>
    public void ConfigureServices(IServiceCollection services)
    {
        // services.AddSingleton<IThemeSource, Themes>();        // colours for the interface:       Themes.cs
        // services.AddSingleton<IMetadataProvider, Source>();   // a source of covers and texts:    Source.cs
        // services.AddHostedService<Worker>();                  // work in the background:          Worker.cs
    }

    // ---------------------------------------------------------------- its addresses

    /// <summary>
    /// What your script asks for. Ask for any of these by adding it to the parameters of a function:
    /// <list type="bullet">
    /// <item><c>IPluginSettings settings</c>: the answers to the form above.</item>
    /// <item><c>IPluginStorage storage</c>: <c>storage.Folder(PluginId)</c>, a folder of your own for what you keep.</item>
    /// <item><c>IShelfHost shelves</c>: series and books as this person may see them, and a search.</item>
    /// <item><c>ILibraryHost library</c>: the libraries, their books, their covers, a scan. It shows everything: check the rights yourself.</item>
    /// <item><c>IReadingHost reading</c>: where people are in their books.</item>
    /// <item><c>IHttpClientFactory http</c>, <c>ILogger&lt;Plugin&gt; log</c>: the Internet, and the log of the server.</item>
    /// </list>
    /// </summary>
    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        var api = routes.MapGroup("/api/plugins/blank-plugin");   // a prefix of your own, so that two plugins never fight over an address

        api.MapGet("/blank-plugin.js", () => File("blank-plugin.js", "text/javascript"));
        api.MapGet("/blank-plugin.css", () => File("blank-plugin.css", "text/css"));

        api.MapGet("/data", Data).RequireAuthorization();                 // anybody who is signed in
        api.MapPost("/save", Save).RequireAuthorization();
        api.MapPost("/admin", ForAdministrators).RequireAuthorization("admin");
    }

    /// <summary>GET api/plugins/blank-plugin/data. In the script: <c>await A.api.get('api/plugins/blank-plugin/data')</c>.</summary>
    private static async Task<IResult> Data(HttpContext http, CancellationToken ct)
    {
        var user = UserId(http);
        return Results.Ok(new { });
    }

    /// <summary>What the script sends to <see cref="Save"/>: name the fields as you like.</summary>
    public record Input(string? Text);

    /// <summary>POST api/plugins/blank-plugin/save. In the script: <c>await A.api.post('api/plugins/blank-plugin/save', { text: 'Hello' })</c>.</summary>
    private static async Task<IResult> Save(Input input, HttpContext http, IPluginStorage storage, CancellationToken ct)
    {
        // await System.IO.File.WriteAllTextAsync(Path.Combine(storage.Folder(PluginId), $"{UserId(http)}.txt"), input.Text, ct);
        return Results.NoContent();
    }

    /// <summary>POST api/plugins/blank-plugin/admin, for administrators only. To say no: <c>Results.BadRequest(new { error = "Why." })</c>.</summary>
    private static async Task<IResult> ForAdministrators(HttpContext http, CancellationToken ct)
    {
        return Results.NoContent();
    }

    // ---------------------------------------------------------------- tools

    /// <summary>Who is asking: the number of their account. An administrator: <c>http.User.IsInRole("admin")</c>.</summary>
    private static int UserId(HttpContext http) => int.Parse(http.User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>A file of web/, from inside the DLL.</summary>
    private static IResult File(string name, string type) =>
        Results.Stream(typeof(Plugin).Assembly.GetManifestResourceStream(name)!, $"{type}; charset=utf-8");
}
