using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;

namespace GameDock;

/// <summary>Una release di GameDock più recente di quella in uso.</summary>
internal sealed record UpdateInfo(Version Version, string Notes, string PageUrl, string? SetupUrl, string? ChecksumsUrl, string SetupName);

/// <summary>
/// Aggiornamenti dell'app tramite le release GitHub: controllo, download dell'installer con verifica
/// SHA-256 e installazione silenziosa (l'installer chiude e riapre GameDock).
/// </summary>
internal static class Updater
{
    private const string LatestApi = "https://api.github.com/repos/fabioferrero90/GameDock/releases/latest";
    public const string ReleasesPage = "https://github.com/fabioferrero90/GameDock/releases/latest";

    public static Version Current => typeof(App).Assembly.GetName().Version is { } v ? new Version(v.Major, v.Minor, v.Build) : new Version(1, 0, 0);

    /// <summary>Installato con l'installer (accanto all'eseguibile c'è il disinstallatore) e non in versione portatile.</summary>
    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    /// <summary>L'ultima release, se è più recente della versione in uso; altrimenti null.</summary>
    public static async Task<UpdateInfo?> CheckAsync(Version? current = null)
    {
        using var request = new System.Net.Http.HttpRequestMessage(System.Net.Http.HttpMethod.Get, LatestApi);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await Net.Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;

        string tag = root.GetProperty("tag_name").GetString() ?? "";
        if (!Version.TryParse(tag.TrimStart('v', 'V'), out var latest)) return null;
        latest = new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build));
        if (latest <= (current ?? Current)) return null;

        string? setupUrl = null, sumsUrl = null, setupName = "";
        foreach (var asset in root.GetProperty("assets").EnumerateArray())
        {
            string name = asset.GetProperty("name").GetString() ?? "";
            string url = asset.GetProperty("browser_download_url").GetString() ?? "";
            if (name.StartsWith("GameDock-Setup-", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                setupUrl = url;
                setupName = name;
            }
            else if (name.Equals("SHA256SUMS.txt", StringComparison.OrdinalIgnoreCase)) sumsUrl = url;
        }

        string notes = root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "";
        string page = root.TryGetProperty("html_url", out var html) ? html.GetString() ?? ReleasesPage : ReleasesPage;
        return new UpdateInfo(latest, notes, page, setupUrl, sumsUrl, setupName);
    }

    /// <summary>Scarica l'installer e ne verifica l'impronta SHA-256 con quella pubblicata nella release.</summary>
    public static async Task<string> DownloadAsync(UpdateInfo update, IProgress<double>? progress = null)
    {
        if (update.SetupUrl == null || update.ChecksumsUrl == null)
            throw new InvalidOperationException(Loc.Tr("La release non contiene l'installer.", "The release has no installer."));

        string sums = await Net.Http.GetStringAsync(update.ChecksumsUrl);
        string? expected = sums.Split('\n')
            .Select(l => l.Trim().Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries))
            .Where(p => p.Length == 2 && p[1].Trim().TrimStart('*').Equals(update.SetupName, StringComparison.OrdinalIgnoreCase))
            .Select(p => p[0].ToLowerInvariant())
            .FirstOrDefault();
        if (expected == null)
            throw new InvalidOperationException(Loc.Tr("Impronta dell'installer non trovata.", "Installer checksum not found."));

        string folder = Path.Combine(Path.GetTempPath(), "GameDock-update");
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, update.SetupName);

        using (var response = await Net.Http.GetAsync(update.SetupUrl, System.Net.Http.HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            long total = response.Content.Headers.ContentLength ?? 0;
            await using var input = await response.Content.ReadAsStreamAsync();
            await using var output = File.Create(path);
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await input.ReadAsync(buffer)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read));
                done += read;
                if (total > 0) progress?.Report((double)done / total);
            }
        }

        string actual;
        await using (var file = File.OpenRead(path))
            actual = Convert.ToHexString(await SHA256.HashDataAsync(file)).ToLowerInvariant();
        if (actual != expected)
        {
            File.Delete(path);
            throw new InvalidOperationException(Loc.Tr("L'impronta dell'installer scaricato non corrisponde: aggiornamento annullato.",
                "The downloaded installer's checksum doesn't match: update cancelled."));
        }
        return path;
    }

    /// <summary>Avvia l'installer in modalità silenziosa: chiude GameDock, aggiorna e lo riapre.</summary>
    public static void RunInstaller(string setupPath)
    {
        App.Log($"Aggiornamento: avvio di {Path.GetFileName(setupPath)}");
        Process.Start(new ProcessStartInfo(setupPath, "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /RESTART=1")
        {
            UseShellExecute = true
        });
    }

    public static void OpenReleasePage(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }
}
