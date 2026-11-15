using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace GameDock;

/// <summary>Informazioni mostrate nell'anteprima di un gioco.</summary>
public sealed class GameInfo
{
    public string AppId { get; init; } = "";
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
/// Recupera e mette in cache (Documenti\GameDock\Cache) i dati dei giochi dallo Store di Steam.
/// Per i giochi non di Steam l'appid si trova con la ricerca per nome di <see cref="OnlineIcons"/>.
/// </summary>
internal static class GameInfoService
{
    private static readonly HttpClient Http = CreateClient();
    private static readonly string Folder = Path.Combine(ConfigStore.Folder, "Cache");
    private static readonly TimeSpan MaxAge = TimeSpan.FromDays(14);

    // In memoria per sessione: elemento → informazioni (null = nessun gioco trovato, non riprovare)
    private static readonly Dictionary<string, Task<GameInfo?>> Pending = new();

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GameDock/1.0");
        return client;
    }

    public static Task<GameInfo?> GetAsync(DockItem item)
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
        try
        {
            string? appId = await OnlineIcons.FindSteamAppIdAsync(item);
            if (appId == null) return null;

            var details = await GetDetailsAsync(appId);
            if (details == null) return null;

            var cover = DownloadImageAsync(appId, "cover", new[]
            {
                $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg",
                $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg"
            });
            var hero = DownloadImageAsync(appId, "hero", new[]
            {
                $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_hero.jpg",
                details.Value.Background
            });

            var d = details.Value;
            return new GameInfo
            {
                AppId = appId,
                Name = d.Name,
                Description = d.Description,
                Developer = d.Developer,
                Publisher = d.Publisher,
                ReleaseDate = d.ReleaseDate,
                Genres = d.Genres,
                Metacritic = d.Metacritic,
                CoverPath = await cover ?? await DownloadImageAsync(appId, "header", new[] { d.Header }),
                HeroPath = await hero
            };
        }
        catch (Exception ex)
        {
            App.Log($"Anteprima gioco: {ex.Message}");
            return null;
        }
    }

    private record struct Details(string Name, string Description, string Developer, string Publisher, string ReleaseDate,
        List<string> Genres, int? Metacritic, string Header, string Background);

    private static async Task<Details?> GetDetailsAsync(string appId)
    {
        Directory.CreateDirectory(Folder);
        string cache = Path.Combine(Folder, $"steam-{appId}-{Loc.Language}.json");
        string? json = null;
        if (File.Exists(cache) && DateTime.Now - File.GetLastWriteTime(cache) < MaxAge)
            json = await File.ReadAllTextAsync(cache);

        if (json == null)
        {
            string url = $"https://store.steampowered.com/api/appdetails?appids={appId}&l={Loc.SteamLanguage}&cc={Loc.SteamCountry}";
            json = await Http.GetStringAsync(url);
            await File.WriteAllTextAsync(cache, json);
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty(appId, out var root) ||
            !root.TryGetProperty("success", out var ok) || !ok.GetBoolean() ||
            !root.TryGetProperty("data", out var data))
            return null;

        string Str(string p) => data.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
        string FirstOf(string p) => data.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0
            ? v[0].GetString() ?? "" : "";

        var genres = new List<string>();
        if (data.TryGetProperty("genres", out var g) && g.ValueKind == JsonValueKind.Array)
            genres.AddRange(g.EnumerateArray().Select(x => x.TryGetProperty("description", out var d) ? d.GetString() ?? "" : "")
                .Where(s => s.Length > 0).Take(4));

        int? metacritic = data.TryGetProperty("metacritic", out var m) && m.TryGetProperty("score", out var score) &&
                          score.TryGetInt32(out int s) ? s : null;
        string date = data.TryGetProperty("release_date", out var rd) && rd.TryGetProperty("date", out var dt)
            ? dt.GetString() ?? "" : "";

        return new Details(Str("name"), CleanText(Str("short_description")), FirstOf("developers"), FirstOf("publishers"),
            date, genres, metacritic, Str("header_image"), Str("background_raw"));
    }

    /// <summary>Le descrizioni di Steam possono contenere tag HTML ed entità (&amp;quot; ecc.).</summary>
    private static string CleanText(string html)
    {
        string text = Regex.Replace(html, "<br\\s*/?>", " ", RegexOptions.IgnoreCase);
        text = Regex.Replace(text, "<[^>]+>", "");
        return WebUtility.HtmlDecode(text).Trim();
    }

    private static async Task<string?> DownloadImageAsync(string appId, string kind, IEnumerable<string?> urls)
    {
        string path = Path.Combine(Folder, $"steam-{appId}-{kind}.jpg");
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
}
