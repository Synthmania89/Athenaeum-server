using Microsoft.EntityFrameworkCore;

namespace AthenaeumServer.Data;

/// <summary>Things to settle once in a database written by an older version, after the migrations.</summary>
public static class Upgrades
{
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
        await db.SaveChangesAsync();
        // 1.6.2: a podcast has episodes, not volumes.
        await db.Items.Where(i => i.NumberKind != NumberKind.None && i.NumberKind != NumberKind.Episode && db.Libraries.Any(l => l.Id == i.LibraryId && l.Kind == LibraryKind.Podcast))
            .ExecuteUpdateAsync(u => u.SetProperty(i => i.NumberKind, NumberKind.Episode));
    }
}
