using System.Text.RegularExpressions;
using AthenaeumServer.Scanning;

namespace AthenaeumServer.Podcasts;

/// <summary>
/// What the name of a file and the feed of its show have in common, and who is invited. A feed says "#1169 - Elon Musk" where the file says
/// "Joe Rogan Experience 1169 Elon Musk [ycPr5-27vSI]"; and few feeds have a field for the guests, but most name them in the title and introduce
/// them in the notes.
/// </summary>
public static partial class EpisodeText
{
    // ------------------------------------------------------------------ which episode

    [GeneratedRegex(@"\s*[\[\(][\w\-]{11}[\]\)]\s*$|\s*\[[^\]]*\]")] private static partial Regex Brackets();
    [GeneratedRegex(@"#\s*(\d{1,5})(?!\d)|\b(?:episode|épisode|ep|folge|episodio|episódio|выпуск|e|n°|no)\s*\.?\s*(\d{1,5})(?!\d)|第\s*(\d{1,5})\s*[回話话]", RegexOptions.IgnoreCase)] private static partial Regex Marked();
    [GeneratedRegex(@"^\s*(\d{1,5})(?=\s*[\-–—:.|_]|\s+\D|\s*$)")] private static partial Regex Leading();

    /// <summary>A title in pieces: its number, and its words without the name of the show.</summary>
    public sealed record Parts(string Whole, int? Number, string[] Words);

    public static Parts Read(string title, string show)
    {
        var t = Brackets().Replace(title, " ").Replace('_', ' ').Trim();
        // The date in front or behind is compared on its own.
        t = Regex.Replace(t, @"^(?:19|20)\d\d[\-. ]?\d\d[\-. ]?\d\d\s*[\-–—_.:]*\s*|\s*[\-–—_.:]*\s*(?:19|20)\d\d[\-.]\d\d[\-.]\d\d$", "").Trim();
        foreach (var name in Shows(show)) if (Regex.Replace(t, $@"(?<![\p{{L}}\p{{N}}]){(name.All(char.IsUpper) ? @"\p{L}{0,12}" : "")}{Regex.Escape(name).Replace(@"\ ", @"[\s\-_.]+")}(?![\p{{L}}\p{{N}}])", " ", RegexOptions.IgnoreCase) is var less && less.Any(char.IsLetterOrDigit)) t = less.Trim(' ', '-', '–', '—', ':', '|', ',', '.', '_');
        int? number = null;
        var m = Marked().Match(t);
        if (!m.Success) m = Leading().Match(t);
        // A year is a year: "2019 in review".
        if (m.Success && int.TryParse(m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value, out var n) && !(m.Value.Trim().Length == 4 && n is > 1990 and < 2050 && !t.Contains('#'))) { number = n; t = t.Remove(m.Index, m.Length); }
        else if (m.Success && t.Contains('#')) { number = int.Parse(m.Groups.Cast<Group>().Skip(1).First(g => g.Success).Value); t = t.Remove(m.Index, m.Length); }
        return new(NameParser.Normalize(t), number, NameParser.Normalize(t).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w is not ("with" or "and" or "the" or "of" or "a" or "avec" or "et" or "le" or "la" or "les" or "de")).ToArray());
    }

    /// <summary>The title without the name of the show and what a download adds, to search for it.</summary>
    public static string Bare(string title, string show)
    {
        var t = Brackets().Replace(title, " ").Replace('_', ' ').Trim();
        foreach (var name in Shows(show)) if (Regex.Replace(t, $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(name).Replace(@"\ ", @"[\s\-_.]+")}(?![\p{{L}}\p{{N}}])", " ", RegexOptions.IgnoreCase) is var less && less.Any(char.IsLetterOrDigit)) t = less;
        return Regex.Replace(Regex.Replace(t, @"[#:|\-–—\[\]()]+", " "), @"\s+", " ").Trim();
    }

    /// <summary>The ways a file writes the name of its show: whole, without "The" or "Podcast", and by its initials.</summary>
    private static IEnumerable<string> Shows(string show)
    {
        var list = new List<string> { show };
        var bare = Regex.Replace(Regex.Replace(show, @"^(the|le|la|les|l'|l’|der|die|das|el|los|il)\s+", "", RegexOptions.IgnoreCase), @"\s+(podcast|show)$|\s+with\s+.*$|\s+avec\s+.*$", "", RegexOptions.IgnoreCase).Trim();
        if (bare.Length > 3) list.Add(bare);
        var initials = string.Concat(bare.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetter(w[0])).Select(w => char.ToUpperInvariant(w[0])));
        if (initials.Length >= 3) list.Add(initials);
        return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(x => x.Length);
    }

    private static Parts Numbered(Parts p, int n)
    {
        if (p.Words.Contains(n.ToString())) return p with { Number = n, Words = p.Words.Where(w => w != n.ToString()).ToArray() };
        return p.Words.FirstOrDefault(w => w.Length is > 1 and < 6 && int.TryParse(w, out _)) is { } other ? p with { Number = int.Parse(other) } : p;
    }

    /// <summary>The number of a long show in the name of a file: "1169 - Elon Musk". A small one may only be the place of the file in its folder.</summary>
    private static int? Place(Parts file) => file.Number is >= 100 ? file.Number : file.Number == null && file.Words.Length > 1 && int.TryParse(file.Words[0], out var n) && n >= 100 ? n : null;

    /// <summary>A title that was cut from the name of its file, and lost the number: "Elon Musk", who came five times.</summary>
    public static bool Cut(string title, string file, string show)
    {
        var (t, f) = (Read(title, show), Read(file, show));
        return t.Number == null && t.Words.Length is > 0 and <= 3 && Place(f) is { } n && t.Words.All(w => f.Words.Contains(w) && w != n.ToString());
    }

    /// <summary>The page of another visit of the same guest: the file says 1169, and the title that it was given #2404.</summary>
    public static bool Mistaken(string title, string file, string show)
    {
        var (t, f) = (Read(title, show), Read(file, show));
        return t.Number != null && t.Words.Length <= 3 && Place(f) is { } n && n != t.Number;
    }

    /// <summary>How sure it is that these two are one episode, from 0 to 1.</summary>
    public static double Score(Parts file, Parts episode, DateTime? fileDate = null, DateTime? episodeDate = null, double fileLength = 0, double? episodeLength = null)
    {
        if (file.Whole.Length > 0 && file.Whole == episode.Whole && (file.Number == episode.Number || file.Number == null || episode.Number == null)) return file.Number == episode.Number ? 1 : .97;
        var both = file.Words.Intersect(episode.Words).Count();
        var mine = file.Words.Length == 0 ? 0 : both / (double)file.Words.Length; var theirs = episode.Words.Length == 0 ? 0 : both / (double)episode.Words.Length;
        var alike = Math.Max(mine, theirs) * .6 + Math.Min(mine, theirs) * .4;
        // "Part 1" and "Part 2" are two episodes, whatever else they share.
        bool Digits(string[] a, string[] b) => a.Where(w => w.All(char.IsDigit)).All(b.Contains);
        if (both > 0 && file.Words.Length > 0 && episode.Words.Length > 0 && !(Digits(file.Words, episode.Words) || Digits(episode.Words, file.Words))) return 0;
        // A number without a "#" is a word like another: "2027 - Oliver Anthony" is #2027, and not the other time he came.
        if (file.Number == null && episode.Number != null) file = Numbered(file, episode.Number.Value);
        else if (episode.Number == null && file.Number != null) episode = Numbered(episode, file.Number.Value);
        var close = fileDate != null && episodeDate != null && Math.Abs((fileDate.Value - episodeDate.Value).TotalHours) <= 36;
        var long_ = fileLength > 60 && episodeLength > 60 && Math.Abs(fileLength - episodeLength.Value) < Math.Max(5, episodeLength.Value * .01);
        if (file.Number != null && episode.Number != null)
        {
            if (file.Number != episode.Number) return 0;
            // The number alone: enough when the file says nothing else, a little less when the feed counts two things ("JRE MMA Show #131").
            if (file.Words.Length == 0) return .8 - Math.Min(.2, episode.Words.Length * .01) + (close || long_ ? .15 : 0);
            return alike >= .5 ? .96 : both > 0 ? .75 + (close || long_ ? .15 : 0) : close || long_ ? .85 : .3;
        }
        if (alike >= .85 && both >= 2) return .9 + (close || long_ ? .05 : 0);
        if (both > 0 && (close || long_)) return alike >= .4 ? .88 : .7;
        if (close && long_) return .85;
        return alike * .7;
    }

    /// <summary>One episode on one side: the names it may go by, its day and its length in seconds.</summary>
    public sealed record Side(Parts[] Names, DateTime? At, double Length, string? Id = null);

    /// <summary>
    /// Which episode each file is, when it is sure: the surest pairs first, and an episode has one file. Every pair would be millions for a long show, so
    /// only those that share a number, a day, or a word that is not everywhere are compared. Among equals, the lowest <paramref name="rather"/>, then the nearest day.
    /// </summary>
    public static Dictionary<int, int> Pair(IReadOnlyList<Side> files, IReadOnlyList<Side> episodes, double sure, CancellationToken ct, Func<int, double>? rather = null)
    {
        static Dictionary<TKey, List<int>> Index<TKey>(IEnumerable<(TKey Key, int N)> all) where TKey : notnull => all.GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.Select(x => x.N).Distinct().ToList());
        var few = Math.Max(12, episodes.Count / 12);
        var words = Index(episodes.SelectMany((e, n) => e.Names.SelectMany(p => p.Words).Distinct().Select(w => (w, n)))).Where(x => x.Value.Count <= few).ToDictionary();
        var wholes = Index(episodes.SelectMany((e, n) => e.Names.Where(p => p.Whole.Length > 0).Select(p => (p.Whole, n))));
        var numbers = Index(episodes.SelectMany((e, n) => e.Names.Where(p => p.Number != null).Select(p => (p.Number!.Value, n))));
        var days = Index(episodes.Select((e, n) => (e.At, n)).Where(x => x.At != null).Select(x => (x.At!.Value.Date, x.n)));
        var ids = episodes.Select((e, n) => (e.Id, n)).Where(x => x.Id != null).GroupBy(x => x.Id!).ToDictionary(g => g.Key, g => g.First().n);
        var pairs = new List<(double Score, int File, int Episode)>();
        for (var f = 0; f < files.Count; f++)
        {
            ct.ThrowIfCancellationRequested();
            var file = files[f];
            if (file.Id != null && ids.TryGetValue(file.Id, out var same)) { pairs.Add((2, f, same)); continue; }
            var near = new HashSet<int>();
            foreach (var p in file.Names)
            {
                near.UnionWith(wholes.GetValueOrDefault(p.Whole) ?? []);
                if (p.Number is { } n) { near.UnionWith(numbers.GetValueOrDefault(n) ?? []); near.UnionWith(words.GetValueOrDefault(n.ToString()) ?? []); }
                foreach (var w in p.Words) { near.UnionWith(words.GetValueOrDefault(w) ?? []); if (int.TryParse(w, out var k)) near.UnionWith(numbers.GetValueOrDefault(k) ?? []); }
            }
            if (file.At is { } day) foreach (var d in new[] { -1, 0, 1 }) near.UnionWith(days.GetValueOrDefault(day.Date.AddDays(d)) ?? []);
            pairs.AddRange(near.Select(e => (Score: file.Names.SelectMany(a => episodes[e].Names.Select(b => Score(a, b, file.At, episodes[e].At, file.Length, episodes[e].Length))).DefaultIfEmpty(0).Max(), f, e)).Where(x => x.Score >= sure).OrderByDescending(x => x.Score).Take(4));
        }
        var found = new Dictionary<int, int>(); var taken = new HashSet<int>();
        foreach (var (_, f, e) in pairs.OrderByDescending(x => x.Score).ThenBy(x => rather?.Invoke(x.Episode) ?? 0).ThenBy(x => Math.Abs(((files[x.File].At ?? default) - (episodes[x.Episode].At ?? default)).TotalHours)))
            if (!found.ContainsKey(f) && !taken.Contains(e)) { found[f] = e; taken.Add(e); }
        return found;
    }

    /// <summary>What the host of the files adds under every episode.</summary>
    [GeneratedRegex(@"(?:\s*(?:Learn more about your ad choices\.?|Visit (?:podcastchoices|megaphone)\.\S+|Hosted on Acast\.[^\n]*|Hébergé par Acast\.[^\n]*|Hosted by Simplecast[^\n]*|See (?:Privacy Policy|omnystudio)[^\n]*|(?:Our )?Privacy Policy at https?://\S+(?:[^\n]*California Privacy Notice[^\n]*)?|Advertising Inquiries: \S+|Privacy & Opt-Out: \S+))+\s*$", RegexOptions.IgnoreCase)] private static partial Regex Fine();
    public static string? WithoutAds(string? notes) => notes == null ? null : Fine().Replace(notes, "").Trim() is { Length: > 1 } left ? left : null;

    // ------------------------------------------------------------------ who is invited

    private const string Particle = @"(?:de|del|della|da|di|dos|du|van|von|der|den|ter|la|le|bin|ben|al|el|zu|af)";
    private const string Word = @"\p{Lu}(?>[\p{L}\p{M}'’\-]*)";
    private const string Name = $@"(?:(?:Dr|Prof|Mr|Mrs|Ms|Sir|Dame|Rev|Fr|Lt|Col|Gen|Sgt|Capt|Sen|Rep|St)\.?\s+)*(?:{Word}|\p{{Lu}}\.(?:\s?\p{{Lu}}\.)*)(?:\s+(?:{Particle}\s+){{0,2}}(?:[""“”'‘’«]\s?[\p{{L}}\d .'’\-]{{2,24}}\s?[""“”'‘’»]|{Word}\.?|\p{{Lu}}\.)){{1,4}}";
    [GeneratedRegex($@"^{Name}$")] private static partial Regex OnlyName();
    [GeneratedRegex(Name)] private static partial Regex AnyName();
    [GeneratedRegex($@"(?:^|[.!?…)»""”]\s*|\n\s*|(?<=\s)[-–—•*]\s*)(?<n>{Name})(?:\s*\([^)]{{1,40}}\))?(?:,[^.,]{{2,60}},)?\s+(?:is|est|ist|es|è|é)\s+(?:currently\s+|also\s+|now\s+)?(?:an?|the|one\s+of|un|une|l['’e]|la|co-|ein|eine|el|un[ao]?|il|um|uma|o|\p{{Ll}})")] private static partial Regex Introduced();
    [GeneratedRegex(@"\b(?:joined\s+(?:today\s+|again\s+|once\s+again\s+|this\s+week\s+|in\s+studio\s+)?by|sits?\s+down\s+with|(?:talks?|speaks?|chats?|conversation|interviews?)\s+(?:to|with)|welcomes?|interviews|guests?(?:\s+(?:is|are|include))?\s*:?|featuring|reçoit|reçoivent|invitée?s?\s*:?|en\s+compagnie\s+de|au\s+micro\s+de|entretien\s+avec|discute\s+avec)\s+", RegexOptions.IgnoreCase)] private static partial Regex Joined();
    [GeneratedRegex(@"\b(?:with|w/|feat\.?|ft\.?|featuring|avec|con|mit|guests?:?|invitée?s?\s*:?)\s+", RegexOptions.IgnoreCase)] private static partial Regex With();
    // Words that begin with a capital in a title and are nobody's name.
    [GeneratedRegex(@"\b(?:Whose|Seconde|Guerre|Watch|Tools?|Science|The|This|That|These|Those|My|Our|Your|His|Her|How|Why|What|When|Where|Who|Is|Are|Be|To|In|On|At|For|From|And|Or|Not|No|New|Best|Part|Episode|Show|Podcast|Live|Bonus|Trailer|Season|Special|Christmas|Year|Day|Week|World|War|Life|Love|Death|Protect|Fight|Companion|Parks|Ask|Me|You|We|It|Le|Les|Une?|Des?|Du|Nos|Notre|Comment|Pourquoi|Quand|Qui|Que|Partie|Saison|University|Institute|Company|Inc|Times|News|Radio|Club|Street|City|States?|House|Office|Games?|Book|Netflix|Spotify|YouTube|Perplexity|Google|Apple|Amazon|Instagram|Twitter|Facebook|Patreon|Learn|Visit|Get|Go|Use|Download|Subscribe|Watch|Listen|Follow|Support|Join|Thank|Thanks|Please|Also|Check|Timestamps|Sponsors?|Monday|Tuesday|Wednesday|Thursday|Friday|Saturday|Sunday|January|February|March|April|June|July|August|September|October|November|December)\b")] private static partial Regex NotNames();
    [GeneratedRegex(@"\b(?:sits?\s+down|joins?\s+(?:us|me|the)|joined|guests?|interviews?|chats?|conversation|talks?\s+(?:to|with)|invit\p{L}*|reçoi\p{L}*|discut\p{L}*|échang\p{L}*)\b", RegexOptions.IgnoreCase)] private static partial Regex Talk();
    [GeneratedRegex(@"\b(?:murder\p{L}*|killers?|killed|victims?|homicide|missing|crimes?|meurtr\p{L}*|assassin\p{L}*|tueur|tueuse|victimes?|disparu\p{L}*)\b", RegexOptions.IgnoreCase)] private static partial Regex Crime();
    // From here on, the notes sell something.
    [GeneratedRegex(@"\b(?:sponsors?|brought\s+to\s+you|use\s+(?:the\s+)?code|promo|learn\s+more\s+about\s+your\s+ad|timestamps?|support\s+(?:this|the)\s+podcast|thank\s+you\s+for\s+listening|hosted\s+by\s+simplecast|voir\s+acast|hébergé)\b", RegexOptions.IgnoreCase)] private static partial Regex Selling();

    /// <summary>What they do, written right behind their name: "Denis Peschanski Historien".</summary>
    [GeneratedRegex(@"\s+(?:Historien|Journaliste|Professeur|Docteur|Membre|Président|Politologue|Avocat|Auteur|Autrice|Écrivain|Directeur|Directrice|Réalisateur|Réalisatrice|Philosophe|Sociologue|Économiste|Journalist|Author|Professor|Director|Historian|Comedian|Actor|Actress|Founder|Host|CEO|Ph\.?D)\p{Ll}{0,3}\b.*$")] private static partial Regex Trade();

    /// <summary>The part of a title where a guest is: "#587 - Julien Durant - Picture Organic Clothing - …", "Nick Offerman (2022)", "“Simon Pegg”".</summary>
    private static (string Text, bool Numbered) Head(string title)
    {
        var bare = Regex.Replace(title, @"\s*[\(\[][^)\]]*[\)\]]", "").Trim(' ', '"', '“', '”', '«', '»');
        var numbered = Regex.Match(bare, @"^\s*(?:#|ep\.?|episode|épisode|e)?\s*\d+\s*[\-–—:.|]*\s*", RegexOptions.IgnoreCase);
        var rest = (numbered.Success ? bare[numbered.Length..] : bare).Split(':')[0];
        return ((numbered.Success ? Regex.Split(rest, @"\s+[\-–—]\s+")[0] : rest).Trim(), numbered.Success);
    }

    /// <summary>
    /// The names in the title and in the notes of one episode. <c>Said</c>: the show says that they are guests, or the title has the very name the
    /// notes introduce. <paramref name="receives"/>: a show that receives people, where a name that is the whole title is a guest.
    /// </summary>
    public static (List<string> Names, bool Said) Guests(string title, string? notes, string show, IEnumerable<string> hosts, bool receives = true)
    {
        var own = hosts.Append(show).Select(Key).Where(k => k.Length > 2).ToList();
        var text = Regex.Replace(notes ?? "", @"[ \t\u00a0]+", " ");
        if (Selling().Match(text) is { Success: true } sell) text = text[..sell.Index];
        if (text.Length > 1500) text = text[..1500];
        var found = new List<string>(); var said = false;
        bool InTitle(string n) => title.Contains(n, StringComparison.OrdinalIgnoreCase);
        void Add(string n, bool explicitly)
        {
            n = Clean(Trade().Replace(n, ""));
            var k = Key(n);
            // "Les Stroud" and "Courtney Love" are names when the title and the notes agree.
            if (k.Length < 4 || n.Length > 49 || !n.Any(char.IsLower) || Regex.IsMatch(n, @"\b\p{Lu}{3,}\b") || (NotNames().IsMatch(n) && !(explicitly && InTitle(n))) || own.Any(o => o.Contains(k) || k.Contains(o))) return;
            if (explicitly) said = true;
            if (found.Any(f => Key(f) is var o && (o.StartsWith(k) || k.StartsWith(o)))) return;
            found.Add(n);
        }

        // "… with Demetrious Johnson", "L'invité : François Bazin, journaliste"
        foreach (Match m in With().Matches(title)) foreach (var n in Listed(title[(m.Index + m.Length)..])) Add(n, true);
        // "Matt McCusker is a comedian, writer and actor."
        foreach (Match m in Introduced().Matches(text)) if (found.Count < 8 && m.Groups["n"].Value is var n) Add(n, InTitle(Clean(n)));
        var (head, numbered) = Head(title);
        // "#964 - Everlast": one word, and the notes begin with it.
        if (found.Count == 0 && Regex.IsMatch(head, @"^\p{Lu}[\p{L}'’]{2,20}$") && Regex.IsMatch(text.TrimStart(), $@"^{Regex.Escape(head)}\s+(?:is|est)\s+(?:an?|the|une?|le|la)\b")) Add(head, true);
        // "#1169 - Elon Musk": nothing but names before the colon, and the notes have them too.
        var pieces = Regex.Split(head, @"\s*[,;&+|]\s*(?:and\s+|et\s+)?|\s+[\-–—]\s+|\s+(?:and|et|x|und|y|e)\s+").Select(p => p.Trim()).Where(p => p.Length > 0).ToList();
        if (receives && pieces.Count > 0 && pieces.All(p => OnlyName().IsMatch(p))) foreach (var p in pieces.Where(p => numbered || text.Contains(p, StringComparison.OrdinalIgnoreCase))) Add(p, false);
        // "Joe is joined by mixed martial artists John Rallo, Matt Serra, and Din Thomas."
        foreach (Match m in Joined().Matches(text))
        {
            var end = Regex.Match(text[(m.Index + m.Length)..], @"(?<!\b(?:Dr|Mr|Mrs|Ms|Prof|St|Jr|Sr|\p{Lu}))[.!?\n]");
            var part = text.Substring(m.Index + m.Length, Math.Min(end.Success ? end.Index : 220, text.Length - m.Index - m.Length));
            foreach (var n in Listed(part).Take(6)) if (found.Count < 8) Add(n, InTitle(Clean(n)) || Regex.IsMatch(m.Value, "guest|invité", RegexOptions.IgnoreCase));
        }
        return (found, said);
    }

    /// <summary>The names of a list: "mixed martial artists John Rallo, Matt Serra, and Din Thomas (UFC)". It ends where something else is told.</summary>
    private static IEnumerable<string> Listed(string s)
    {
        var first = true;
        foreach (var piece in Regex.Split(s, @"\s*[,;&]\s*(?:and\s+|et\s+)?|\s+(?:and|et|und|y|e)\s+"))
        {
            var m = AnyName().Match(piece);
            // In front of the first name there may be what they do; after it, only another name goes on with the list.
            if (!m.Success || (m.Index > 0 && !Regex.IsMatch(piece[..m.Index], @"^[\p{Ll}\s\-/'’]+$"))) { if (first) continue; yield break; }
            first = false;
            yield return m.Value;
            if (m.Index + m.Length < piece.TrimEnd().Length && !Regex.IsMatch(piece[(m.Index + m.Length)..], @"^\s*(?:\([^)]*\)|[-–—].*)?\s*$")) yield break;
        }
    }

    private static string Clean(string n) => Regex.Replace(Regex.Replace(n, @"^(?:(?:Mr|Mrs|Ms|Dr|Prof|Rev|Lt|Col|Gen|Sgt|Capt|Sen|Rep|Professor|Professeur|Doctor|Docteur|Senator|Special|Guests?)\.?\s+)+|(?<=\s)[""“”'‘’«]\s?[\p{L}\d .'’\-]{2,24}\s?[""“”'‘’»]\s+", ""), @"['’]s$", "").Trim(' ', ',', '-', '–', '—', '’', '\'').TrimEnd('.');
    private static string Key(string s) => Metadata.Names.KeyOf(Clean(s));

    /// <summary>
    /// The guests of the episodes of one show. Names are taken from the notes only for a show that receives people, where every fourth episode says
    /// so; elsewhere, only when a title does. Whoever is in the title of a story about a murder was not invited.
    /// </summary>
    public static Func<string, string?, List<string>> GuestsOf(string show, IReadOnlyCollection<string> hosts, IEnumerable<(string Title, string? Notes)> episodes)
    {
        var list = episodes.Take(400).ToList();
        var sample = list.Select(e => Guests(e.Title, e.Notes, show, hosts, false)).ToList();
        var receives = sample.Count(g => g.Said) >= Math.Max(2, sample.Count * .25);
        // "Nick Offerman", "“Simon Pegg”": the name of somebody is the title, and the notes speak of a talk, not of a crime.
        if (!receives && list.Count(e => Head(e.Title) is var h && OnlyName().IsMatch(h.Text) && !NotNames().IsMatch(h.Text) && (h.Numbered || e.Notes?.Contains(h.Text) == true)) >= Math.Max(3, list.Count * .35))
            receives = list.Count(e => e.Notes != null && Talk().IsMatch(e.Notes)) >= list.Count * .2 && list.Count(e => e.Notes != null && Crime().IsMatch(e.Notes)) < list.Count * .2;
        // Whoever is there nearly every time is not a guest.
        var regular = receives ? sample.SelectMany(g => g.Names.Select(Key)).GroupBy(k => k).Where(g => g.Count() > Math.Max(12, sample.Count * .15)).Select(g => g.Key).ToHashSet() : [];
        return (title, notes) => Guests(title, notes, show, hosts, receives) is var g && (receives || g.Said) ? g.Names.Where(n => !regular.Contains(Key(n))).ToList() : [];
    }
}
