using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GameDock;

/// <summary>Informazioni mostrate nell'anteprima di un gioco.</summary>
public sealed record GameInfo
{
    public string Source { get; init; } = "";  // Steam, Microsoft Store, Epic Games, Wikipedia
    public string Name { get; init; } = "";
    public string Description { get; init; } = "";
    public string Developer { get; init; } = "";
    public string Publisher { get; init; } = "";
    public string ReleaseDate { get; init; } = "";
    public List<string> Genres { get; init; } = new();
    public int? Metacritic { get; init; }
    public string? CoverPath { get; init; }   // copertina verticale
    public string? HeroPath { get; init; }    // immagine larga di sfondo
}

/// <summary>
/// Recupera e mette in cache (Documenti\GameDock\Cache) i dati dei giochi da più cataloghi pubblici,
/// senza account né chiavi: Microsoft Store (giochi Xbox), Epic Games Store, Steam e, come ultima
/// risorsa, Wikipedia. Viene usata la prima fonte che trova il gioco.
/// </summary>
internal static class GameInfoService
{
    private static HttpClient Http => Net.Http;
    private static readonly string Folder = Path.Combine(ConfigStore.Folder, "Cache");
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(14);

    // In memoria per sessione: elemento → informazioni (null = nessun gioco trovato, non riprovare)
    private static readonly Dictionary<string, Task<GameInfo?>> Pending = new();

    public static async Task<GameInfo?> GetAsync(DockItem item)
    {
        var info = await LookupAsync(item);
        if (!File.Exists(item.CustomCover)) return info;
        return (info ?? new GameInfo { Name = item.Name }) with { CoverPath = item.CustomCover };
    }

    private static Task<GameInfo?> LookupAsync(DockItem item)
    {
        string key = $"{Loc.Language}|{item.Launch}|{item.Path}|{item.Name}";
        lock (Pending)
        {
            if (!Pending.TryGetValue(key, out var task))
            {
                task = LoadAsync(item);
                Pending[key] = task;
            }
            return task;
        }
    }

    /// <summary>Dimentica i risultati in memoria (es. dopo il cambio di lingua).</summary>
    public static void Reset()
    {
        lock (Pending) Pending.Clear();
    }

    private static async Task<GameInfo?> LoadAsync(DockItem item)
    {
        foreach (var provider in Providers(item))
        {
            try
            {
                if (await provider() is { } info) return info;
            }
            catch (Exception ex)
            {
                App.Log($"Anteprima gioco ({item.Name}): {ex.Message}");
            }
        }
        return null;
    }

    /// <summary>Fonti in ordine di affidabilità per l'elemento: prima quella del suo negozio.</summary>
    private static IEnumerable<Func<Task<GameInfo?>>> Providers(DockItem item)
    {
        string name = string.IsNullOrWhiteSpace(item.OriginalName) ? item.Name : item.OriginalName!;

        string? familyName = XboxFamilyName(item.Launch);
        if (familyName != null) yield return () => FromMicrosoftStoreAsync(familyName);

        bool epic = item.Store == GameScanner.Epic ||
                    item.Launch?.StartsWith("com.epicgames.launcher:", StringComparison.OrdinalIgnoreCase) == true ||
                    GameLocator.Locate(item).EpicAppName != null; // collegamento a un gioco installato da Epic
        if (epic) yield return () => FromEpicAsync(name);

        yield return () => FromSteamAsync(item);
        if (!epic) yield return () => FromEpicAsync(name);
        yield return () => FromWikipediaAsync(name);
    }

    // ------------------------------------------------------------------ Steam

    internal static async Task<string?> SteamCoverAsync(string appId)
    {
        string language = Loc.SteamLanguage;
        string key = $"steam-{appId}-cover-{language}";
        string? cached = await DownloadImageAsync(key, Array.Empty<string>());
        if (cached != null) return cached;
        var urls = new List<string>();
        try
        {
            var common = await OnlineIcons.SteamMetadataAsync(appId);
            var capsule = common.GetProperty("library_assets_full").GetProperty("library_capsule");
            foreach (var lang in new[] { language, "english" }.Distinct())
                foreach (var size in new[] { "image2x", "image" })
                    if (capsule.TryGetProperty(size, out var images) && Str(images, lang) is { Length: > 0 } path)
                        urls.Add($"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{appId}/{path}");
        }
        catch (Exception ex) { App.Log($"Steam cover {appId}: {ex.Message}"); }
        return await DownloadImageAsync(key, urls) ?? await DownloadImageAsync($"steam-{appId}-cover", new[]
        {
            $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg",
            $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg"
        });
    }

    private static async Task<GameInfo?> FromSteamAsync(DockItem item)
    {
        string? appId = await OnlineIcons.FindSteamAppIdAsync(item);
        if (appId == null) return null;

        string json = await GetJsonCachedAsync($"steam-{appId}-{Loc.Language}.json",
            $"https://store.steampowered.com/api/appdetails?appids={appId}&l={Loc.SteamLanguage}&cc={Loc.SteamCountry}");
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(appId, out var root) ||
            !root.TryGetProperty("success", out var ok) || !ok.GetBoolean() ||
            !root.TryGetProperty("data", out var data))
            return null;

        var genres = new List<string>();
        if (data.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array)
            genres.AddRange(g.EnumerateArray().Select(x => Str(x, "description")).Where(s => s.Length > 0).Take(4));
        int? metacritic = data.TryGetProperty("metacritic", out var m) && m.TryGetProperty("score", out var score) &&
                          score.TryGetInt32(out int s) ? s : null;
        string date = data.TryGetProperty("release_date", out var rd) ? Str(rd, "date") : "";

        var cover = SteamCoverAsync(appId);
        var hero = DownloadImageAsync($"steam-{appId}-hero", new[]
        {
            $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_hero.jpg",
            Str(data, "background_raw")
        });

        return new GameInfo
        {
            Source = "Steam",
            Name = Str(data, "name"),
            Description = CleanText(Str(data, "short_description")),
            Developer = First(data, "developers"),
            Publisher = First(data, "publishers"),
            ReleaseDate = date,
            Genres = genres,
            Metacritic = metacritic,
            CoverPath = await cover ?? await DownloadImageAsync($"steam-{appId}-header", new[] { Str(data, "header_image") }),
            HeroPath = await hero
        };
    }

    // ------------------------------------------------------------------ Microsoft Store (Xbox / Game Pass)

    /// <summary>"shell:AppsFolder\Nome_editore!App" → "Nome_editore" (PackageFamilyName).</summary>
    private static string? XboxFamilyName(string? launch)
    {
        if (launch == null) return null;
        var m = Regex.Match(launch, @"shell:AppsFolder\\([^!]+)!", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

    private static async Task<GameInfo?> FromMicrosoftStoreAsync(string familyName)
    {
        string market = Loc.IsItalian ? "IT" : "US", language = Loc.IsItalian ? "it-it" : "en-us";
        string json = await GetJsonCachedAsync($"ms-{familyName}-{Loc.Language}.json",
            "https://displaycatalog.mp.microsoft.com/v7.0/products/lookup?alternateId=PackageFamilyName" +
            $"&value={Uri.EscapeDataString(familyName)}&market={market}&languages={language}&fieldsTemplate=details");
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("Products", out var products) || products.GetArrayLength() == 0) return null;
        var product = products[0];
        if (!product.TryGetProperty("LocalizedProperties", out var lps) || lps.GetArrayLength() == 0) return null;
        var lp = lps[0];

        // Immagini: URL senza schema ("//store-images...") che accettano la larghezza richiesta come parametro
        string Image(params string[] purposes)
        {
            if (!lp.TryGetProperty("Images", out var images)) return "";
            foreach (var purpose in purposes)
                foreach (var img in images.EnumerateArray())
                    if (Str(img, "ImagePurpose") == purpose && Str(img, "Uri") is { Length: > 0 } uri)
                        return (uri.StartsWith("//") ? "https:" + uri : uri);
            return "";
        }

        string description = Str(lp, "ShortDescription");
        if (description.Length == 0) description = Shorten(Str(lp, "ProductDescription"), 420);

        string date = "";
        if (product.TryGetProperty("MarketProperties", out var mps) && mps.GetArrayLength() > 0 &&
            DateTime.TryParse(Str(mps[0], "OriginalReleaseDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var released) &&
            released.Year < 2100) // le date segnaposto sono nel 9998
            date = released.Year.ToString();

        var genres = new List<string>();
        if (product.TryGetProperty("Properties", out var props))
        {
            if (props.TryGetProperty("Categories", out var cats) && cats.ValueKind == JsonValueKind.Array)
                genres.AddRange(cats.EnumerateArray().Select(c => c.GetString() ?? "").Where(c => c.Length > 0).Take(3));
            else if (Str(props, "Category") is { Length: > 0 } category)
                genres.Add(category);
        }

        string id = Regex.Replace(familyName, "[^A-Za-z0-9._-]", "_");
        string cover = Image("Poster", "BoxArt", "BrandedKeyArt");
        string hero = Image("SuperHeroArt", "TitledHeroArt", "Screenshot");
        return new GameInfo
        {
            Source = "Microsoft Store",
            Name = Str(lp, "ProductTitle"),
            Description = CleanText(description),
            Developer = Str(lp, "DeveloperName"),
            Publisher = Str(lp, "PublisherName"),
            ReleaseDate = date,
            Genres = genres,
            CoverPath = await DownloadImageAsync($"ms-{id}-cover", new[] { cover.Length > 0 ? cover + "?w=420" : "" }),
            HeroPath = await DownloadImageAsync($"ms-{id}-hero", new[] { hero.Length > 0 ? hero + "?w=1920" : "" })
        };
    }

    // ------------------------------------------------------------------ Epic Games Store

    /// <summary>Indirizzo della pagina Epic ricavato dal titolo: "Grand Theft Auto V" → "grand-theft-auto-v".</summary>
    private static string EpicSlug(string name)
    {
        string s = name.ToLowerInvariant().Replace("&", " and ").Replace("'", "").Replace("’", "");
        s = Regex.Replace(s, "[®™©]", "");
        s = Regex.Replace(s, "[^a-z0-9]+", "-");
        return s.Trim('-');
    }

    private static async Task<GameInfo?> FromEpicAsync(string name)
    {
        string slug = EpicSlug(name);
        if (slug.Length < 2) return null;
        string locale = Loc.IsItalian ? "it" : "en-US";

        string json;
        try
        {
            json = await GetJsonCachedAsync($"epic-{slug}-{Loc.Language}.json",
                $"https://store-content-ipv4.ak.epicgames.com/api/{locale}/content/products/{slug}");
        }
        catch (HttpRequestException) { return null; } // nessuna pagina con questo nome

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!root.TryGetProperty("pages", out var pages) || pages.GetArrayLength() == 0) return null;
        var page = pages.EnumerateArray().FirstOrDefault(p => Str(p, "type") == "productHome");
        if (page.ValueKind != JsonValueKind.Object) page = pages[0];
        if (!page.TryGetProperty("data", out var data)) return null;

        var about = data.TryGetProperty("about", out var a) ? a : default;
        var heroEl = data.TryGetProperty("hero", out var h) ? h : default;
        var meta = data.TryGetProperty("meta", out var mt) ? mt : default;

        string description = Str(about, "shortDescription");
        if (description.Length == 0) description = Shorten(Str(about, "description"), 420);
        string heroUrl = Str(heroEl, "backgroundImageUrl");
        if (description.Length == 0 && heroUrl.Length == 0) return null;

        string date = DateTime.TryParse(Str(meta, "releaseDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var released)
            ? released.Year.ToString() : "";
        var genres = new List<string>();
        if (meta.ValueKind == JsonValueKind.Object && meta.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array)
            genres.AddRange(tags.EnumerateArray().Select(t => Pretty(t.GetString() ?? "")).Where(t => t.Length > 0).Take(3));

        return new GameInfo
        {
            Source = "Epic Games",
            Name = Str(root, "productName") is { Length: > 0 } productName ? productName : name,
            Description = CleanText(description),
            Developer = Str(about, "developerAttribution"),
            Publisher = Str(about, "publisherAttribution"),
            ReleaseDate = date,
            Genres = genres,
            CoverPath = await DownloadImageAsync($"epic-{slug}-cover", new[] { Str(heroEl, "portraitBackgroundImageUrl") }),
            HeroPath = await DownloadImageAsync($"epic-{slug}-hero", new[] { heroUrl })
        };
    }

    /// <summary>Tag Epic come "SINGLE_PLAYER" → "Single player".</summary>
    private static string Pretty(string tag)
    {
        string t = tag.Replace('_', ' ').Trim().ToLowerInvariant();
        return t.Length == 0 ? "" : char.ToUpperInvariant(t[0]) + t[1..];
    }

    // ------------------------------------------------------------------ Wikipedia (ultima risorsa)

    private static async Task<GameInfo?> FromWikipediaAsync(string name)
    {
        string lang = Loc.IsItalian ? "it" : "en";
        string title = Uri.EscapeDataString(name.Replace(' ', '_'));
        string json;
        try
        {
            json = await GetJsonCachedAsync($"wiki-{EpicSlug(name)}-{lang}.json",
                $"https://{lang}.wikipedia.org/api/rest_v1/page/summary/{title}?redirect=true");
        }
        catch (HttpRequestException) { return null; }

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (Str(root, "type") == "disambiguation") return null;
        string extract = Str(root, "extract");
        // Solo voci che parlano davvero di un videogioco
        if (extract.Length == 0 || !Regex.IsMatch(extract, Loc.IsItalian ? "videogioc" : "video game", RegexOptions.IgnoreCase))
            return null;

        string image = root.TryGetProperty("originalimage", out var img) ? Str(img, "source") : "";
        string? path = await DownloadImageAsync($"wiki-{EpicSlug(name)}", new[] { image });
        return new GameInfo
        {
            Source = "Wikipedia",
            Name = Str(root, "title") is { Length: > 0 } t ? t : name,
            Description = Shorten(extract, 420),
            CoverPath = path,
            HeroPath = path
        };
    }

    // ------------------------------------------------------------------ utilità

    private static async Task<string> GetJsonCachedAsync(string cacheName, string url)
    {
        Directory.CreateDirectory(Folder);
        string cache = Path.Combine(Folder, cacheName);
        if (File.Exists(cache) && DateTime.Now - File.GetLastWriteTime(cache) < MaxAge)
            return await File.ReadAllTextAsync(cache);

        string json = await Http.GetStringAsync(url);
        await File.WriteAllTextAsync(cache, json);
        return json;
    }

    private static async Task<string?> DownloadImageAsync(string name, IEnumerable<string?> urls)
    {
        string path = Path.Combine(Folder, name + ".jpg");
        if (File.Exists(path) && new FileInfo(path).Length > 0) return path;
        foreach (var url in urls.Where(u => !string.IsNullOrEmpty(u)))
        {
            try
            {
                byte[] data = await Http.GetByteArrayAsync(url);
                if (data.Length < 1024) continue;
                Directory.CreateDirectory(Folder);
                await File.WriteAllBytesAsync(path, data);
                return path;
            }
            catch { }
        }
        return null;
    }

    private static string Str(JsonElement e, string property) =>
        e.ValueKind == JsonValueKind.Object && e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() ?? "" : "";

    private static string First(JsonElement e, string property) =>
        e.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0
            ? v[0].GetString() ?? "" : "";

    /// <summary>Le descrizioni possono contenere HTML, markdown ed entità (&amp;quot; ecc.).</summary>
    private static string CleanText(string text)
    {
        text = Regex.Replace(text, "<br\\s*/?>", " ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        text = Regex.Replace(text, @"[*_#`]+", "");
        text = Regex.Replace(text, @"\s+", " ");
        return WebUtility.HtmlDecode(text).Trim();
    }

    private static string Shorten(string text, int max)
    {
        text = CleanText(text);
        if (text.Length <= max) return text;
        int cut = text.LastIndexOf(". ", max, StringComparison.Ordinal);
        return cut > max / 2 ? text[..(cut + 1)] : text[..max].TrimEnd() + "…";
    }
}
