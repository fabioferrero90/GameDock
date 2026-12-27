using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameDock;

/// <summary>
/// Icone di qualità prese da Steam: l'icona ufficiale del client (.ico fino a 256 px) o la copertina
/// del gioco ritagliata a quadrato. I file scaricati restano in Documenti\GameDock\Icons.
/// </summary>
internal static class OnlineIcons
{
    public const int MinGoodSize = 128;

    private static HttpClient Http => Net.Http;
    private static readonly string Folder = Path.Combine(ConfigStore.Folder, "Icons");
// ------------------------------------------------------------------ appid di Steam

    /// <summary>
    /// Trova l'appid Steam dell'elemento: dal comando di avvio (Steam, Hydra), dagli argomenti di un
    /// collegamento .lnk di Hydra, oppure cercando il nome nel negozio Steam.
    /// </summary>
    public static async Task<string?> FindSteamAppIdAsync(DockItem item)
    {
        if (FromText(item.Launch) is { } fromLaunch) return fromLaunch;
        // Eseguibile dentro una libreria di Steam: l'appid è nel manifest
        if (GameLocator.Locate(item).SteamAppId is { } local) return local;
        // Gioco installato da Epic: cercarlo per nome su Steam rischia di trovare un'altra edizione
        if (GameLocator.Locate(item).EpicAppName != null && item.Store != GameScanner.Steam) return null;

        if (item.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(item.Path) &&
            FromText(ShellLink.Read(item.Path)?.Arguments) is { } fromLink)
            return fromLink;

        // Ricerca per nome: accetta solo corrispondenze quasi esatte per non prendere il gioco sbagliato
        foreach (var name in new[] { item.OriginalName, item.Name }.Where(n => !string.IsNullOrWhiteSpace(n)).Distinct())
        {
            string? id = await SearchStoreAsync(name!);
            if (id != null) return id;
        }
        return null;
    }

    private static string? FromText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        var m = Regex.Match(text, @"steam://rungameid/(\d+)");
        if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(text, @"shop=steam&objectId=(\d+)", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : null;
    }

private static async Task<string?> SearchStoreAsync(string name)
    {
        string wanted = Normalize(name);
        if (wanted.Length < 3) return null;
        try
        {
            string url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(name)}&cc=it&l=italian";
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url));
            if (!doc.RootElement.TryGetProperty("items", out var items)) return null;
            // Prima il nome identico; altrimenti, tra quelli che iniziano col nome cercato, il più corto
            // (es. "Grand Theft Auto V" → "... Legacy" prima di "... Enhanced", che è un'altra edizione)
            var candidates = items.EnumerateArray().Take(5)
                .Select(it => (Name: Normalize(it.GetProperty("name").GetString() ?? ""), Id: it.GetProperty("id").GetRawText().Trim('"')))
                .ToList();
            var exact = candidates.FirstOrDefault(c => c.Name == wanted);
            if (exact.Id != null) return exact.Id;
            if (wanted.Length >= 5)
                return candidates.Where(c => c.Name.StartsWith(wanted)).OrderBy(c => c.Name.Length).Select(c => c.Id).FirstOrDefault();
        }
        catch { }
        return null;
    }

    private static string Normalize(string s) => Names.Normalize(s);

    // ------------------------------------------------------------------ download

    private static readonly System.Collections.Generic.Dictionary<string, Task<JsonElement>> Metadata = new();

    internal static Task<JsonElement> SteamMetadataAsync(string appId)
    {
        lock (Metadata)
        {
            if (!Metadata.TryGetValue(appId, out var task) || task.IsFaulted || task.IsCanceled)
                Metadata[appId] = task = FetchAsync();
            return task;
        }

        async Task<JsonElement> FetchAsync()
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://api.steamcmd.net/v1/info/{appId}"));
            return doc.RootElement.GetProperty("data").GetProperty(appId).GetProperty("common").Clone();
        }
    }

    /// <summary>Icona ufficiale del client Steam; null se non esiste o è più piccola di <paramref name="minSize"/>.</summary>
    public static async Task<string?> DownloadClientIconAsync(string appId, int minSize = MinGoodSize)
    {
        string path = Path.Combine(Folder, $"steam-{appId}-icon.ico");
        if (File.Exists(path) && IcoMaxSize(File.ReadAllBytes(path)) >= Math.Max(1, minSize)) return path;
        try
        {
            var common = await SteamMetadataAsync(appId);
            if (!common.TryGetProperty("clienticon", out var hashEl) || hashEl.GetString() is not { Length: > 0 } hash) return null;
            foreach (var host in new[] { "shared.akamai", "shared.fastly", "cdn.cloudflare" })
            {
                string prefix = host == "cdn.cloudflare" ? "steamcommunity/public" : "community_assets";
                try
                {
                    byte[] ico = await Http.GetByteArrayAsync(
                        $"https://{host}.steamstatic.com/{prefix}/images/apps/{appId}/{hash}.ico");
                    if (IcoMaxSize(ico) < Math.Max(1, minSize)) continue;
                    Directory.CreateDirectory(Folder);
                    await File.WriteAllBytesAsync(path, ico);
                    return path;
                }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
            }
            return null;
        }
        catch { return null; }
    }

    /// <summary>Copertina verticale di Steam ritagliata al centro in un quadrato 512x512.</summary>
    public static async Task<string?> DownloadCoverAsync(string appId)
    {
        string path = Path.Combine(Folder, $"steam-{appId}-cover.png");
        if (File.Exists(path)) return path;
        foreach (var url in new[]
                 {
                     $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900_2x.jpg",
                     $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/library_600x900.jpg",
                     $"https://shared.cloudflare.steamstatic.com/store_item_assets/steam/apps/{appId}/header.jpg"
                 })
        {
            try
            {
                byte[] data = await Http.GetByteArrayAsync(url);
                string? saved = SaveSquareCrop(data, path);
                if (saved != null) return saved;
            }
            catch { }
        }
        return null;
    }

    private static string? SaveSquareCrop(byte[] data, string path)
    {
        var decoder = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource src = decoder.Frames[0];
        int side = Math.Min(src.PixelWidth, src.PixelHeight);
        var crop = new CroppedBitmap(src, new Int32Rect((src.PixelWidth - side) / 2, (src.PixelHeight - side) / 2, side, side));
        double scale = 512.0 / side;
        var scaled = new TransformedBitmap(crop, new ScaleTransform(scale, scale));

        Directory.CreateDirectory(Folder);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(scaled));
        using var fs = File.Create(path);
        encoder.Save(fs);
        return path;
    }

    /// <summary>Lato massimo tra le immagini contenute in un file .ico.</summary>
    public static int IcoMaxSize(byte[] ico)
    {
        if (ico.Length < 6 || ico[0] != 0 || ico[2] != 1) return 0;
        int count = BitConverter.ToUInt16(ico, 4), max = 0;
        for (int i = 0; i < count && 6 + 16 * i + 16 <= ico.Length; i++)
        {
            int w = ico[6 + 16 * i];
            max = Math.Max(max, w == 0 ? 256 : w);
        }
        return max;
    }

    /// <summary>
    /// true se l'icona attuale dell'elemento è di bassa qualità. Si guarda la risoluzione della fonte vera
    /// (Windows ingrandisce da solo un'icona da 32 px a 256, quindi l'immagine estratta non basta).
    /// </summary>
    public static bool IsLowRes(DockItem item) => SourceResolution(item.IconSource, 0) < MinGoodSize;

    /// <summary>Lato massimo disponibile per l'icona di un file: .ico, eseguibile, collegamento o immagine.</summary>
    public static int SourceResolution(string path, int depth)
    {
        if (depth > 3 || string.IsNullOrEmpty(path)) return 0;
        try
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".ico") return File.Exists(path) ? IcoMaxSize(File.ReadAllBytes(path)) : 0;
            if (ext is ".exe" or ".dll") return ExeIcons.MaxSize(path);
            if (ext == ".lnk")
            {
                // L'icona del collegamento, se impostata, altrimenti quella del file di destinazione
                var link = ShellLink.Read(path);
                string? target = link?.Target, iconLocation = link?.IconLocation;
                if (!string.IsNullOrEmpty(iconLocation))
                {
                    string iconFile = Environment.ExpandEnvironmentVariables(iconLocation.Split(',')[0].Trim('"'));
                    if (iconFile.Length > 0) return SourceResolution(iconFile, depth + 1);
                }
                return SourceResolution(target ?? "", depth + 1);
            }
        }
        catch { return 0; }
        return IconHelper.GetIcon(path) is BitmapSource bmp ? bmp.PixelWidth : 0;
    }

}
