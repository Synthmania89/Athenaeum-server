using AthenaeumServer.Data;

namespace AthenaeumServer.Metadata;

/// <summary>The fields of an entry by their name, as they are written in the padlocks and in the origins: "summary", "authors", "saga"…</summary>
public static class Fields
{
    public static readonly string[] OfItem = ["title", "saga", "authors", "artists", "narrators", "guests", "summary", "genres", "tags", "publisher", "language", "isbn", "year", "ageRating", "rating", "cover", "ids"];
    public static readonly string[] OfSeries = ["name", "originalName", "authors", "artists", "narrators", "studios", "summary", "genres", "tags", "publisher", "language", "year", "status", "ageRating", "rating", "cover", "backdrop", "origin", "ids"];
    /// <summary>Those that name people. "studios" is on a series only.</summary>
    public static readonly string[] People = ["authors", "artists", "narrators", "studios"];

    public static string? Names(Series s, string field) => field switch { "authors" => s.Authors, "artists" => s.Artists, "narrators" => s.Narrators, "studios" => s.Studios, _ => null };
    public static string? Names(Item i, string field) => field switch { "authors" => i.Authors, "artists" => i.Artists, "narrators" => i.Narrators, "guests" => i.Guests, _ => null };
    public static void Names(Series s, string field, string? value) { switch (field) { case "authors": s.Authors = value; break; case "artists": s.Artists = value; break; case "narrators": s.Narrators = value; break; case "studios": s.Studios = value; break; } }
    public static void Names(Item i, string field, string? value) { switch (field) { case "authors": i.Authors = value; break; case "artists": i.Artists = value; break; case "narrators": i.Narrators = value; break; case "guests": i.Guests = value; break; } }

    /// <summary>Copies what one entry says of a field to another copy of it.</summary>
    public static void Copy(Item from, Item to, string field)
    {
        switch (field)
        {
            case "title": to.Title = from.Title; break;
            case "saga": (to.Saga, to.SagaNumber) = (from.Saga, from.SagaNumber); break;
            case "authors" or "artists" or "narrators" or "guests": Names(to, field, Names(from, field)); break;
            case "summary": to.Summary = from.Summary; break;
            case "genres": to.Genres = from.Genres; break;
            case "tags": to.Tags = from.Tags; break;
            case "publisher": to.Publisher = from.Publisher; break;
            case "language": to.Language = from.Language; break;
            case "isbn": to.Isbn = from.Isbn; break;
            case "year": to.Year = from.Year; break;
            case "ageRating": to.AgeRating = from.AgeRating; break;
            case "rating": (to.Rating, to.RatingCheckedAt) = (from.Rating, from.RatingCheckedAt); break;
            case "cover": (to.CoverKey, to.CoverBlurhash, to.CoverAspect, to.CoverLocked) = (from.CoverKey, from.CoverBlurhash, from.CoverAspect, from.CoverLocked); break;
            case "ids": (to.ProviderIds, to.MetadataFetchedAt, to.MetadataCheckedAt, to.WorkId) = (from.ProviderIds, from.MetadataFetchedAt, from.MetadataCheckedAt, from.WorkId); break;
        }
    }
    public static void Copy(Series from, Series to, string field)
    {
        switch (field)
        {
            case "name": (to.Name, to.SortName) = (from.Name, from.SortName); break;
            case "originalName": to.OriginalName = from.OriginalName; break;
            case "authors" or "artists" or "narrators" or "studios": Names(to, field, Names(from, field)); break;
            case "summary": to.Summary = from.Summary; break;
            case "genres": to.Genres = from.Genres; break;
            case "tags": to.Tags = from.Tags; break;
            case "publisher": to.Publisher = from.Publisher; break;
            case "language": to.Language = from.Language; break;
            case "year": to.Year = from.Year; break;
            case "status": to.Status = from.Status; break;
            case "ageRating": to.AgeRating = from.AgeRating; break;
            case "rating": (to.Rating, to.RatingCheckedAt) = (from.Rating, from.RatingCheckedAt); break;
            case "cover": (to.CoverKey, to.CoverBlurhash, to.CoverAspect, to.CoverLocked) = (from.CoverKey, from.CoverBlurhash, from.CoverAspect, from.CoverLocked); break;
            case "backdrop": (to.BackdropKey, to.BackdropBlurhash, to.BackdropSource, to.BackdropCheckedAt, to.BannerKey, to.PosterKey) = (from.BackdropKey, from.BackdropBlurhash, from.BackdropSource, from.BackdropCheckedAt, from.BannerKey, from.PosterKey); break;
            case "origin": (to.Origin, to.LongStrip) = (from.Origin, from.LongStrip); break;
            case "ids": (to.ProviderIds, to.MetadataFetchedAt, to.MetadataCheckedAt) = (from.ProviderIds, from.MetadataFetchedAt, from.MetadataCheckedAt); break;
        }
    }

    private static readonly Item NoItem = new(); private static readonly Series NoSeries = new();

    /// <summary>Empties a field. False: there was nothing in it.</summary>
    public static bool Clear(Item i, string field) { var had = Has(i, field); Copy(NoItem, i, field); return had; }
    public static bool Clear(Series s, string field)
    {
        var had = Has(s, field);
        // A series always has a name: the caller gives it that of its folder.
        if (field != "name") Copy(NoSeries, s, field);
        return had;
    }

    private static bool Is(string? v) => !string.IsNullOrWhiteSpace(v) && v != "{}";
    public static bool Has(Item i, string field) => field switch
    {
        "title" => Is(i.Title), "saga" => Is(i.Saga), "authors" or "artists" or "narrators" or "guests" => Is(Names(i, field)), "summary" => Is(i.Summary), "genres" => Is(i.Genres), "tags" => Is(i.Tags), "publisher" => Is(i.Publisher),
        "language" => Is(i.Language), "isbn" => Is(i.Isbn), "year" => i.Year != null, "ageRating" => Is(i.AgeRating), "rating" => i.Rating != null, "cover" => i.CoverLocked, "ids" => Is(i.ProviderIds) || i.MetadataFetchedAt != null, _ => false,
    };
    public static bool Has(Series s, string field) => field switch
    {
        "name" => true, "originalName" => Is(s.OriginalName), "authors" or "artists" or "narrators" or "studios" => Is(Names(s, field)), "summary" => Is(s.Summary), "genres" => Is(s.Genres), "tags" => Is(s.Tags), "publisher" => Is(s.Publisher),
        "language" => Is(s.Language), "year" => s.Year != null, "status" => Is(s.Status), "ageRating" => Is(s.AgeRating), "rating" => s.Rating != null, "cover" => s.CoverLocked, "backdrop" => Is(s.BackdropKey ?? s.BannerKey ?? s.PosterKey), "origin" => Is(s.Origin),
        "ids" => Is(s.ProviderIds) || s.MetadataFetchedAt != null, _ => false,
    };

    /// <summary>The names without this one; null when nobody is left. The same object: this one was not among them.</summary>
    public static string? Without(string? names, string key)
    {
        if (string.IsNullOrWhiteSpace(names)) return names;
        // "Hobb, Robin" is one person, with a comma in the name.
        if (Metadata.Names.Split(names, true) is [var only] && Metadata.Names.KeyOf(only) == key) return null;
        var all = names.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); var left = all.Where(n => Metadata.Names.KeyOf(n) != key).ToArray();
        return left.Length == all.Length ? names : left.Length == 0 ? null : string.Join(", ", left);
    }
    public static string? Instead(string? names, string key, string by)
    {
        var without = Without(names, key);
        if (ReferenceEquals(without, names)) return names;
        // In the same place among the others.
        var all = Metadata.Names.Split(names, true) is [var only] && Metadata.Names.KeyOf(only) == key ? [only] : names!.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return string.Join(", ", all.Select(n => Metadata.Names.KeyOf(n) == key ? by : n).DistinctBy(Metadata.Names.KeyOf));
    }
    public static string With(string? names, string name) => string.IsNullOrWhiteSpace(names) ? name : Metadata.Names.Split(names, true).Any(n => Metadata.Names.KeyOf(n) == Metadata.Names.KeyOf(name)) ? names : $"{names}, {name}";

    public static string Lock(string locks, string field, bool on = true)
    {
        var all = ByHand.Locks(locks);
        if (on) all.Add(field); else all.Remove(field);
        return string.Join(',', all);
    }
}
