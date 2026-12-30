using System.Net;
using System.Text;
using Athenaeum.Companion;
using Athenaeum.Plugins;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AthenaeumServer.Tests;

/// <summary>The companion: the end of a book stays safe, nothing is spent beyond the limit, and nothing leaves the house without a yes.</summary>
public class CompanionTests
{
    private sealed class Place : IPluginStorage { public string Dir { get; } = Path.Combine(Path.GetTempPath(), "athenaeum-companion-" + Guid.NewGuid().ToString("N")[..8]); public string Folder(Guid id) => Directory.CreateDirectory(Dir).FullName; }
    private sealed class Outside(HttpMessageHandler h) : IOutsideHost { public HttpClient Guarded { get; } = new(h); public HttpClient Open => Guarded; }
    /// <summary>A service that writes down all that it is told.</summary>
    private sealed class Listener : HttpMessageHandler
    {
        public List<string> Told { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            var body = await r.Content!.ReadAsStringAsync(ct); lock (Told) Told.Add(body); var said = body.Contains("JSON object") ? """{\"summary\":\"Something happens.\",\"people\":[{\"name\":\"Mara\",\"says\":\"She waits.\"}]}""" : "You were at sea.";
            return new(HttpStatusCode.OK) { Content = new StringContent($"{{\"message\":{{\"content\":\"{said}\"}},\"done\":false}}\n{{\"message\":{{\"content\":\"\"}},\"done\":true,\"prompt_eval_count\":100,\"eval_count\":20}}\n", Encoding.UTF8, "application/x-ndjson") };
        }
    }
    private sealed class Texts(Func<HostText> now) : ITextHost { public Task<HostText?> TextAsync(int item, int user, CancellationToken ct) => Task.FromResult<HostText?>(now()); }

    /// <summary>Every sentence says where it is: "c3-17" is the seventeenth of the chapter 3.</summary>
    private static HostText Book(int part, int letter) { var parts = Enumerable.Range(0, 8).Select(c => new HostTextPart($"Chapter {c}", string.Join('\n', Enumerable.Range(0, c == 5 ? 900 : 120).Select(n => $"Sentence c{c}-{n} of a long story by the sea.")), c / 8.0)).ToList(); return new(1, "The Sea", "Ida Brook", "en", "v1", parts) { Part = part, Letter = letter, Percent = .5 }; }

    [Fact]
    public async Task Not_a_word_of_what_comes_after_the_page_is_ever_sent()
    {
        var home = new Place(); var ear = new Listener(); var book = Book(4, 0); book = book with { Letter = book.Parts[4].Text.IndexOf("c4-60 ", StringComparison.Ordinal) }; var purse = new Purse(home) { Mind = new("ollama", "http://192.168.1.10:11434", "owl") }; var notes = new Notes(new Texts(() => book), new Speaker(new Outside(ear)), purse, NullLogger<Notes>.Instance);
        using var stop = new CancellationTokenSource(); await notes.StartAsync(stop.Token); notes.Begin(7, 1, "en"); for (var n = 0; n < 200 && notes.JobOf(7, 1) is { Running: true }; n++) await Task.Delay(30); await notes.StopAsync(default);
        Assert.Null(notes.JobOf(7, 1)!.Error); Assert.Equal(4, notes.Of(book, "en").Count);
        var story = new StringBuilder(); await foreach (var w in notes.StoryAsync(purse.Mind, book, "fr", 7, default)) story.Append(w); await foreach (var w in notes.AnswerAsync(purse.Mind, book, "en", "What does sentence c4-90 say, and c6-3? The sea, the story, the sentence?", null, [], 7, default)) story.Append(w);
        Assert.Equal("You were at sea.You were at sea.", story.ToString()); var all = string.Join('\n', ear.Told).Replace("What does sentence c4-90 say, and c6-3?", ""); Assert.Contains("c4-59 ", all); Assert.Contains("c0-0 ", all);
        for (var n = 60; n < 120; n++) Assert.DoesNotContain($"c4-{n} ", all); foreach (var c in new[] { 5, 6, 7 }) Assert.DoesNotContain($"c{c}-", all);
        // The same chapters are not read twice.
        var told = ear.Told.Count; var again = new Notes(new Texts(() => book), new Speaker(new Outside(ear)), purse, NullLogger<Notes>.Instance); await again.StartAsync(default); again.Begin(8, 1, "en"); for (var n = 0; n < 100 && again.JobOf(8, 1) is { Running: true }; n++) await Task.Delay(30); await again.StopAsync(default); Assert.Equal(told, ear.Told.Count);
        Directory.Delete(home.Dir, true);
    }

    [Fact]
    public void Pieces_are_the_same_for_everybody_and_a_finished_book_is_whole()
    {
        var a = Notes.Pieces(Book(0, 0)); var b = Notes.Pieces(Book(7, 50)); Assert.Equal(a, b); Assert.True(a.Count > 9); Assert.All(a, p => Assert.True(p.Text.Length <= 16_500)); Assert.Equal("Chapter 5 (2)", a.First(p => p.Part == 5 && p.From > 0).Title);
        Assert.Equal((0, ""), Notes.Here(Book(0, 0), a)); Assert.Equal(a.Count, Notes.Here(Book(0, 0) with { Finished = true }, a).Done);
        var middle = Notes.Here(Book(5, a.First(p => p.Part == 5 && p.From > 0).From + 100), a); Assert.Equal(100, middle.Now.Length); Assert.Equal(6, middle.Done);
    }

    [Fact]
    public void The_limit_of_the_month_is_never_passed()
    {
        var home = new Place(); var purse = new Purse(home); var m = new Mind("anthropic", "https://api.example.com", "big") { In = 3, Out = 15, Limit = 1, PerDay = 0 }; purse.Mind = m;
        // 100 000 tokens read and 10 000 written cost 0.45: twice is held, a third is refused even before the others are paid.
        using var one = purse.Hold(m, 100_000, 10_000, 1); using var two = purse.Hold(m, 100_000, 10_000, 1); Assert.Throws<MindException>(() => purse.Hold(m, 100_000, 10_000, 1));
        two.Dispose(); purse.Paid(m, new Took { In = 200_000, Out = 10_000, Sure = true }); Assert.Equal(.75, purse.Spent, 6); Assert.Throws<MindException>(() => purse.Hold(m, 100_000, 10_000, 1)); one.Dispose(); Assert.Throws<MindException>(() => purse.Hold(m, 100_000, 10_000, 1)); purse.Hold(m, 10_000, 1_000, 1).Dispose();
        Assert.Equal(.75, new Purse(home).Spent, 6);
        // Without a price nothing can be counted; at home nothing has to be.
        Assert.Throws<MindException>(() => purse.Hold(m with { In = 0, Out = 0 }, 10, 10, 1)); purse.Hold(m with { Url = "http://nas.local:1234/v1", In = 0, Out = 0 }, 10_000_000, 10, 1).Dispose();
        var few = m with { Url = "http://192.168.0.9", PerDay = 2 }; purse.Hold(few, 1, 1, 5).Dispose(); purse.Hold(few, 1, 1, 5).Dispose(); Assert.Throws<MindException>(() => purse.Hold(few, 1, 1, 5)); purse.Hold(few, 1, 1, 6).Dispose();
        Directory.Delete(home.Dir, true);
    }

    [Fact]
    public void Away_from_home_a_yes_is_asked_and_only_for_that_service()
    {
        var home = new Place(); var purse = new Purse(home) { Mind = new("openai", "https://api.example.com/v1", "m") { Key = "secret" } }; Assert.False(purse.Agreed(1)); purse.Agree(1); Assert.True(purse.Agreed(1)); Assert.False(purse.Agreed(2));
        purse.Mind = purse.Mind with { Url = "https://other.example.com/v1" }; Assert.False(purse.Agreed(1)); purse.Mind = purse.Mind with { Url = "http://192.168.1.4:11434" }; Assert.True(purse.Agreed(2)); Directory.Delete(home.Dir, true);
        foreach (var u in new[] { "http://localhost:1", "http://127.0.0.1", "http://10.1.2.3", "http://172.20.0.4", "http://[fd00::5]:80", "http://ollama:11434", "http://nas.lan" }) Assert.True(new Mind("ollama", u, "x").Home, u);
        foreach (var u in new[] { "https://api.openai.com/v1", "http://172.40.0.4", "http://11.0.0.1", "https://192.168.1.4.evil.com", "http://10.example.com", "http://[2001:db8::1]" }) Assert.False(new Mind("ollama", u, "x").Home, u);
    }
}
