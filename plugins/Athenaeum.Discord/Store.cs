using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using Athenaeum.Plugins;
using Microsoft.Extensions.Logging;

namespace Athenaeum.Discord;

/// <summary>A linked Discord account. <see cref="Session"/>: the card that is on the profile now, to take it back even after a restart.</summary>
public record Link(string Access, string Refresh, DateTime ExpiresAt, string? Name, string? Avatar, DateTime Since, string? Session = null);

public record Person
{
    public Choices Choices { get; init; } = new();
    public Link? Link { get; init; }
    /// <summary>Discord no longer accepts the link: the person has to do it again.</summary>
    public bool Lost { get; init; }
    /// <summary>What the browser told last: the language, and the minutes to UTC (as JavaScript counts them).</summary>
    public string Lang { get; init; } = "en";
    public int TimeZone { get; init; }
}

/// <summary>For the whole server, set by an administrator in the plugin's page.</summary>
public record Setup
{
    /// <summary>The public id of the Discord application. Not a secret.</summary>
    public string App { get; init; } = "";
    /// <summary>Address of this server as seen from the Internet; empty: the one that administrators use, when it is a public one.</summary>
    public string Address { get; init; } = "";
    public string Seen { get; init; } = "";
    /// <summary>auto, here, web, owl.</summary>
    public string Covers { get; init; } = "auto";
    public bool AdminsOnly { get; init; }
    /// <summary>May cards have a button that opens this server?</summary>
    public bool Open { get; init; } = true;
}

/// <summary>people.json and setup.json, in the folder of the plugin. The tokens are in it: it never leaves the server.</summary>
public class Store
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _folder;
    private readonly ILogger<Store> _log;
    private readonly ConcurrentDictionary<int, Person> _people;
    private readonly Lock _write = new();
    private Setup _setup;
    /// <summary>Signs the addresses of the covers: without it, anybody could go through them all.</summary>
    public byte[] Key { get; }

    public Store(IPluginStorage storage, ILogger<Store> log)
    {
        (_folder, _log) = (storage.Folder(DiscordPlugin.PluginId), log);
        Directory.CreateDirectory(_folder);
        _people = Read<ConcurrentDictionary<int, Person>>("people.json") ?? new();
        _setup = Read<Setup>("setup.json") ?? new();
        var key = Path.Combine(_folder, "covers.key");
        try { Key = File.ReadAllBytes(key); } catch (IOException) { Key = []; }
        if (Key.Length != 32) { Key = RandomNumberGenerator.GetBytes(32); File.WriteAllBytes(key, Key); }
    }

    public string Folder(string name) { var f = Path.Combine(_folder, name); Directory.CreateDirectory(f); return f; }
    public Person Of(int user) => _people.GetValueOrDefault(user) ?? new();
    public IEnumerable<(int User, Person Person)> Linked => _people.Where(p => p.Value.Link != null).Select(p => (p.Key, p.Value));
    public Setup Setup => _setup;

    public Person Change(int user, Func<Person, Person> change)
    {
        lock (_write)
        {
            var next = change(Of(user));
            _people[user] = next;
            Write("people.json", _people);
            return next;
        }
    }
    public void ChangeSetup(Func<Setup, Setup> change) { lock (_write) { _setup = change(_setup); Write("setup.json", _setup); } }

    private T? Read<T>(string name) where T : class
    {
        var file = Path.Combine(_folder, name);
        try { return File.Exists(file) ? JsonSerializer.Deserialize<T>(File.ReadAllBytes(file), Json) : null; }
        catch (Exception ex) when (ex is JsonException or IOException) { _log.LogWarning(ex, "{File} of the Discord plugin cannot be read", name); return null; }
    }

    private void Write<T>(string name, T value)
    {
        var file = Path.Combine(_folder, name);
        try
        {
            var tmp = file + ".tmp";
            File.WriteAllBytes(tmp, JsonSerializer.SerializeToUtf8Bytes(value, Json));
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(tmp, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.Move(tmp, file, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log.LogWarning(ex, "{File} of the Discord plugin cannot be written", name); }
    }
}
