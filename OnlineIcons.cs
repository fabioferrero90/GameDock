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

    private static readonly HttpClient Http = CreateClient();
    private static readonly string Folder = Path.Combine(ConfigStore.Folder, "Icons");

    private static HttpClient CreateClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("GameDock/1.0");
        return client;
    }

    // ------------------------------------------------------------------ appid di Steam

    /// <summary>
    /// Trova l'appid Steam dell'elemento: dal comando di avvio (Steam, Hydra), dagli argomenti di un
    /// collegamento .lnk di Hydra, oppure cercando il nome nel negozio Steam.
    /// </summary>
    public static async Task<string?> FindSteamAppIdAsync(DockItem item)
    {
        if (FromText(item.Launch) is { } fromLaunch) return fromLaunch;

        if (item.Path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && File.Exists(item.Path) &&
            FromText(ShortcutArguments(item.Path)) is { } fromLink)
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

    private static string? ShortcutArguments(string lnk)
    {
        try
        {
            var shell = Type.GetTypeFromProgID("WScript.Shell");
            if (shell == null) return null;
            dynamic ws = Activator.CreateInstance(shell)!;
            return (string)ws.CreateShortcut(lnk).Arguments;
        }
        catch { return null; }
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
            foreach (var it in items.EnumerateArray().Take(5))
            {
                string found = Normalize(it.GetProperty("name").GetString() ?? "");
                bool match = found == wanted || (wanted.Length >= 5 && found.StartsWith(wanted));
                if (match) return it.GetProperty("id").GetRawText().Trim('"');
            }
        }
        catch { }
        return null;
    }

    private static string Normalize(string s) =>
        new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    // ------------------------------------------------------------------ download

    /// <summary>Icona ufficiale del client Steam; null se non esiste o è più piccola di <paramref name="minSize"/>.</summary>
    public static async Task<string?> DownloadClientIconAsync(string appId, int minSize = MinGoodSize)
    {
        string path = Path.Combine(Folder, $"steam-{appId}-icon.ico");
        if (File.Exists(path) && IcoMaxSize(File.ReadAllBytes(path)) >= minSize) return path;
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync($"https://api.steamcmd.net/v1/info/{appId}"));
            var common = doc.RootElement.GetProperty("data").GetProperty(appId).GetProperty("common");
            if (!common.TryGetProperty("clienticon", out var hashEl) || hashEl.GetString() is not { Length: > 0 } hash) return null;

            byte[] ico = await Http.GetByteArrayAsync(
                $"https://cdn.cloudflare.steamstatic.com/steamcommunity/public/images/apps/{appId}/{hash}.ico");
            if (IcoMaxSize(ico) < minSize) return null;

            Directory.CreateDirectory(Folder);
            await File.WriteAllBytesAsync(path, ico);
            return path;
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
                var (target, iconLocation) = ReadShortcut(path);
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

    private static (string? Target, string? IconLocation) ReadShortcut(string lnk)
    {
        try
        {
            var shell = Type.GetTypeFromProgID("WScript.Shell");
            if (shell == null) return (null, null);
            dynamic ws = Activator.CreateInstance(shell)!;
            dynamic link = ws.CreateShortcut(lnk);
            string target = link.TargetPath, icon = link.IconLocation;
            return (target, icon == ",0" ? null : icon);
        }
        catch { return (null, null); }
    }
}
