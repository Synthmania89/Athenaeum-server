using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

/// <summary>Things to settle once in a database written by an older version, after the migrations.</summary>
public static class Upgrades
{
    /// <summary>There until the metadata service has gone over what an older version left incomplete.</summary>
    public const string MetadataTodo = "upgrade.people.todo";

    public static async Task RunAsync(AppDb db)
    {
        // 1.6.1: which series are 18+.
        var left = await db.Series.Where(s => s.Adult == null).ToListAsync();
        foreach (var s in left) s.Adult = AdultContent.Is(s.AgeRating, s.Genres, s.Tags);

        // 1.6.1: the rainbow logo is the default. The appearance page used to save the old default ("b") along with a
        // theme or a font, without anyone choosing it: forgotten once, and whatever is picked from now on stays.
        if (await db.Settings.FindAsync("upgrade.logo") == null)
        {
            if (await db.Settings.FindAsync("ui.logo") is { Value: "b" } old) db.Settings.Remove(old);
            db.Settings.Add(new Setting { Key = "upgrade.logo", Value = "1.6.1" });
        }
        // 1.6.1: a library called "Hentai" was open to everyone until someone ticked "18+".
        if (await db.Settings.FindAsync("upgrade.adultLibraries") == null)
        {
            foreach (var l in await db.Libraries.Where(l => !l.Adult).ToListAsync()) if (AdultContent.Named(l.Name)) l.Adult = true;
            db.Settings.Add(new Setting { Key = "upgrade.adultLibraries", Value = "1.6.1" });
        }
        // 1.6.2: the project's own plugins are in the catalog. A list saved before then did not know them: added once, and
        // whoever takes the repository out afterwards is obeyed.
        if (await db.Settings.FindAsync("upgrade.repositories") == null)
        {
            if (await db.Settings.FindAsync("plugins.repositories") is { } saved && SettingsService.Defaults.TryGetValue("plugins.repositories", out var ours))
                try
                {
                    var list = System.Text.Json.Nodes.JsonNode.Parse(ours)!.AsArray();
                    foreach (var r in System.Text.Json.Nodes.JsonNode.Parse(saved.Value) as System.Text.Json.Nodes.JsonArray ?? [])
                        if (r != null && (string?)r["url"] != (string?)list[0]!["url"]) list.Add(r.DeepClone());
                    saved.Value = list.ToJsonString();
                }
                catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidOperationException) { db.Settings.Remove(saved); }
            db.Settings.Add(new Setting { Key = "upgrade.repositories", Value = "1.6.2" });
        }
        // 2.0: ratings of books are kept, and what a first source did not know is asked to the others. Entries that miss something get one more look.
        if (await db.Settings.FindAsync("upgrade.fillIn") == null)
        {
            // Apple Books is a new source of books, with summaries and ratings: it goes at the end of a list somebody arranged.
            foreach (var kind in new[] { "book", "comic" })
                if (await db.Settings.FindAsync($"metadata.order.{kind}") is { Value.Length: > 0 } order && !order.Value.Split(',').Contains("itunes")) order.Value += ",itunes";
            await db.Items.Where(i => i.MetadataFetchedAt != null && db.Libraries.Any(l => l.Id == i.LibraryId && (l.Kind == LibraryKind.Book || l.Kind == LibraryKind.Audiobook)) && (i.Summary == null || i.Genres == null || i.Rating == null))
                .ExecuteUpdateAsync(u => u.SetProperty(i => i.MetadataCheckedAt, (DateTime?)null));
            await db.Series.Where(s => s.MetadataFetchedAt != null && (s.Library!.Kind == LibraryKind.Comic || s.Library.Kind == LibraryKind.Manga) && (s.Summary == null || s.Genres == null || s.Rating == null))
                .ExecuteUpdateAsync(u => u.SetProperty(s => s.MetadataCheckedAt, (DateTime?)null));
            // The ones no source knew: there is a new source, and titles are also searched without what a file name adds.
            await db.Items.Where(i => i.MetadataFetchedAt == null).ExecuteUpdateAsync(u => u.SetProperty(i => i.MetadataCheckedAt, (DateTime?)null));
            await db.Series.Where(s => s.MetadataFetchedAt == null).ExecuteUpdateAsync(u => u.SetProperty(s => s.MetadataCheckedAt, (DateTime?)null));
            db.Settings.Add(new Setting { Key = "upgrade.fillIn", Value = "2.0.0" });
        }
        // 2.2: a new server begins with the open databases. One that was running keeps the order it had, which until 2.1 was written nowhere.
        if (await db.Settings.FindAsync("upgrade.engine") == null)
        {
            if (await db.Series.AnyAsync())
                foreach (var (kind, order) in new[] { ("book", "googlebooks,itunes,openlibrary,hardcover,inventaire,wikidata"), ("audiobook", "audible,audnexus,itunes,audiosilo,googlebooks,openlibrary,librivox,musicbrainz,inventaire,wikidata") })
                    if (await db.Settings.FindAsync($"metadata.order.{kind}") == null) db.Settings.Add(new Setting { Key = $"metadata.order.{kind}", Value = order });
            // Series of books, narrators and credits are new: every book that was found is looked at once more, by its ids, without a search.
            await db.Items.Where(i => i.MetadataFetchedAt != null && db.Libraries.Any(l => l.Id == i.LibraryId && (l.Kind == LibraryKind.Book || l.Kind == LibraryKind.Audiobook))).ExecuteUpdateAsync(u => u.SetProperty(i => i.MetadataCheckedAt, (DateTime?)null));
            // A book that names no cover: its first page may show one. The next scan reads it again; what was corrected stays.
            await db.Items.Where(i => i.CoverKey == null && i.Format == ItemFormat.Epub).ExecuteUpdateAsync(u => u.SetProperty(i => i.Signature, ""));
            db.Settings.Add(new Setting { Key = "upgrade.engine", Value = "2.2.0" });
        }
        // 2.3: those who draw have a place of their own, podcasts have hosts and guests, and each episode its own page.
        if (await db.Settings.FindAsync("upgrade.people") == null)
        {
            if (await db.Series.AnyAsync())
            {
                // Asked once more by their ids: a source that knows who wrote and who drew puts them apart.
                await db.Series.Where(s => s.MetadataFetchedAt != null && s.Library!.Kind != LibraryKind.Book && s.Library.Kind != LibraryKind.Audiobook).ExecuteUpdateAsync(u => u.SetProperty(s => s.MetadataCheckedAt, (DateTime?)null));
                // Sagas and trilogies have a page of their own now.
                await db.Series.Where(s => s.ItemCount > 1 && (s.Library!.Kind == LibraryKind.Book || s.Library.Kind == LibraryKind.Audiobook)).ExecuteUpdateAsync(u => u.SetProperty(s => s.MetadataCheckedAt, (DateTime?)null));
                // Every name is read again: a book that was identified while the index was passing over it could be left without its authors.
                await db.Series.ExecuteUpdateAsync(u => u.SetProperty(s => s.Indexed, false));
                await db.Items.ExecuteUpdateAsync(u => u.SetProperty(i => i.Indexed, false));
                // Books that were found without an author, and episodes that carry the page of their show: done in the background, once.
                db.Settings.Add(new Setting { Key = MetadataTodo, Value = "2.3.0" });
            }
            db.Settings.Add(new Setting { Key = "upgrade.people", Value = "2.3.0" });
        }
        // 2.3.1: the year 101 was the date that Calibre writes when it does not know it.
        if (await db.Settings.FindAsync("upgrade.years") == null)
        {
            await db.Items.Where(i => i.Year == 101 && !i.LockedFields.Contains("year")).ExecuteUpdateAsync(u => u.SetProperty(i => i.Year, (int?)null).SetProperty(i => i.MetadataCheckedAt, (DateTime?)null));
            await db.Series.Where(s => s.Year == 101 && !s.LockedFields.Contains("year")).ExecuteUpdateAsync(u => u.SetProperty(s => s.Year, s => db.Items.Where(i => i.SeriesId == s.Id).Min(i => i.Year)));
            db.Settings.Add(new Setting { Key = "upgrade.years", Value = "2.3.1" });
        }
        // 2.4.1: "1169 - Elon Musk" could get the page of another of his visits. The files are read again, and the episodes looked for by their number.
        if (await db.Settings.FindAsync("upgrade.visits") == null)
        {
            var again = false;
            foreach (var i in await db.Items.Include(i => i.Series).Where(i => i.MetadataFetchedAt != null && i.Title != null && i.ProviderIds.Contains("\"guid\"") && i.Series!.Library!.Kind == LibraryKind.Podcast && !i.LockedFields.Contains("title")).ToListAsync())
            {
                var (day, name) = Scanning.NameParser.SplitDate(Path.GetFileNameWithoutExtension(i.FileName));
                if (!Podcasts.EpisodeText.Mistaken(i.Title!, name, i.Series!.Name)) continue;
                (i.Title, i.Summary, i.Guests, i.PublishedAt, i.Year) = (Podcasts.EpisodeText.Bare(name, i.Series.Name), null, null, day, null);
                (i.ProviderIds, i.Sources, i.MetadataFetchedAt, i.MetadataCheckedAt, i.Signature, i.Indexed) = ("{}", "{}", null, null, "", false);
                (i.CoverKey, i.CoverBlurhash, i.CoverLocked) = (null, null, false);
                i.Series.Indexed = false; again = true;
            }
            if (again && await db.Settings.FindAsync(MetadataTodo) == null) db.Settings.Add(new Setting { Key = MetadataTodo, Value = "2.4.1" });
            db.Settings.Add(new Setting { Key = "upgrade.visits", Value = "2.4.1" });
        }
        // 2.5: a series of books known only to Audible could take the square picture of its recording. The first book gives its cover back.
        if (await db.Settings.FindAsync("upgrade.paperCovers") == null)
        {
            foreach (var s in await db.Series.Include(s => s.Items).Where(s => s.CoverKey != null && s.Library!.Kind == LibraryKind.Book && db.Artworks.Any(a => a.Key == s.CoverKey && a.Kind == Athenaeum.Plugins.ImageKind.AudiobookCover)).ToListAsync())
            {
                var first = s.Items.OrderBy(i => i.IsSpecial).ThenBy(i => i.SortKey).FirstOrDefault(i => i.CoverKey != null && i.CoverKey != s.CoverKey);
                (s.CoverKey, s.CoverBlurhash, s.CoverAspect, s.CoverLocked) = (first?.CoverKey, first?.CoverBlurhash, first?.CoverAspect ?? .7f, false);
            }
            db.Settings.Add(new Setting { Key = "upgrade.paperCovers", Value = "2.5.0" });
        }
        await db.SaveChangesAsync();
        // 1.6.2: a podcast has episodes, not volumes.
        await db.Items.Where(i => i.NumberKind != NumberKind.None && i.NumberKind != NumberKind.Episode && db.Libraries.Any(l => l.Id == i.LibraryId && l.Kind == LibraryKind.Podcast))
            .ExecuteUpdateAsync(u => u.SetProperty(i => i.NumberKind, NumberKind.Episode));
    }
}
