using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameDock;

/// <summary>Cosa c'è dietro un'icona della dock: identificativi del negozio, eseguibile e cartella del gioco.</summary>
internal sealed class Located
{
    /// <summary>Comando di avvio, URL di un collegamento web o destinazione e argomenti di un .lnk.</summary>
    public string Text = "";
    /// <summary>Eseguibile reale (anche risolvendo collegamenti e libreria di Hydra), se esiste.</summary>
    public string? Target;
    public string? SteamAppId, EpicAppName, XboxFamily;
    /// <summary>Cartella di installazione del gioco: un processo avviato da qui appartiene all'elemento.</summary>
    public string? Folder;
}

internal static class GameLocator
{
    private static readonly Dictionary<DockItem, (Located Info, DateTime Time)> Cache = new();
    private static readonly object Lock = new();

    /// <summary>Risultato in cache per 5 minuti (letture di collegamenti e manifest dei negozi).</summary>
    public static Located Locate(DockItem item)
    {
        lock (Lock)
        {
            if (Cache.TryGetValue(item, out var c) && DateTime.Now - c.Time < TimeSpan.FromMinutes(5)) return c.Info;
        }
        var info = Resolve(item);
        lock (Lock) Cache[item] = (info, DateTime.Now);
        return info;
    }

    public static void Forget(DockItem item)
    {
        lock (Lock) Cache.Remove(item);
    }

    private static Located Resolve(DockItem item)
    {
        var info = new Located();
        if (item.Kind != DockItemKind.App) return info;
        try
        {
            info.Text = LaunchText(item, out info.Target);

            if (Regex.Match(info.Text, @"steam://(?:rungameid|run|launch)/(\d+)", RegexOptions.IgnoreCase) is { Success: true } steam)
            {
                info.SteamAppId = steam.Groups[1].Value;
                info.Folder = SteamFolder(info.SteamAppId);
            }
            else if (Regex.Match(info.Text, @"com\.epicgames\.launcher://apps/([^?\s""]+)", RegexOptions.IgnoreCase) is { Success: true } epic)
            {
                info.EpicAppName = Uri.UnescapeDataString(epic.Groups[1].Value).Split(':').Last();
                info.Folder = EpicFolder(info.EpicAppName);
            }
            else if (Regex.Match(info.Text, @"shell:AppsFolder\\([^!\s""]+)!", RegexOptions.IgnoreCase) is { Success: true } xbox)
            {
                info.XboxFamily = xbox.Groups[1].Value;
                int content = item.Path.IndexOf(@"\Content\", StringComparison.OrdinalIgnoreCase);
                info.Folder = content > 0 ? item.Path[..content] : Directory.Exists(item.Path) ? item.Path : null;
            }

            // Collegamento di Hydra: l'eseguibile del gioco è nel suo database
            if (info.Target == null && HydraExe(info.Text) is { } hydraExe) info.Target = hydraExe;

            if (info.Target == null && !IsShortcut(item.Path) && File.Exists(item.Path)) info.Target = item.Path;
            if (info.Folder == null && info.Target != null) info.Folder = FolderOf(info.Target);
            if (info.Folder == null && Directory.Exists(item.Path) && item.Store != null) info.Folder = item.Path;
            if (info.Folder != null && (!Directory.Exists(info.Folder) || IsGenericFolder(info.Folder))) info.Folder = null;

            // Collegamento normale a un gioco di Steam o Epic: si riconosce il negozio dalla cartella
            if (info.Folder != null && info.SteamAppId == null && info.EpicAppName == null && info.XboxFamily == null)
            {
                info.SteamAppId = SteamAppByFolder(info.Folder);
                if (info.SteamAppId == null) info.EpicAppName = EpicAppByFolder(info.Folder);
            }
        }
        catch (Exception ex) { App.Log($"Risoluzione di {item.Name}: {ex.Message}"); }
        return info;
    }

    public static bool IsShortcut(string path) =>
        path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".url", StringComparison.OrdinalIgnoreCase);

    /// <summary>Comando di avvio, contenuto di un collegamento web o destinazione e argomenti di un .lnk.</summary>
    private static string LaunchText(DockItem item, out string? target)
    {
        target = null;
        var parts = new List<string> { item.Launch ?? "" };
        if (item.Path.EndsWith(".url", StringComparison.OrdinalIgnoreCase) && File.Exists(item.Path))
        {
            try { parts.AddRange(File.ReadLines(item.Path).Where(l => l.StartsWith("URL=", StringComparison.OrdinalIgnoreCase))); }
            catch { }
        }
        else if (ShellLink.Read(item.Path) is { } link)
        {
            parts.Add(link.Target);
            parts.Add(link.Arguments);
            // Un collegamento con un URI negli argomenti punta al launcher, non al gioco
            if (File.Exists(link.Target) && !link.Arguments.Contains("://") &&
                !link.Target.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase)) target = link.Target;
        }
        return string.Join(" ", parts);
    }

    // ------------------------------------------------------------------ cartelle dei giochi

    private static string? SteamFolder(string appId)
    {
        foreach (var apps in GameScanner.SteamAppsFolders())
        {
            string acf = Path.Combine(apps, $"appmanifest_{appId}.acf");
            if (!File.Exists(acf)) continue;
            try
            {
                var m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
                if (m.Success) return Path.Combine(apps, "common", m.Groups[1].Value.Replace(@"\\", @"\"));
            }
            catch { }
        }
        return null;
    }

    /// <summary>Avviso da mostrare sull'icona (aggiornamento in attesa, installazione incompleta...), o null.</summary>
    public static string? Status(DockItem item)
    {
        var info = Locate(item);
        try
        {
            if (info.SteamAppId != null)
            {
                foreach (var apps in GameScanner.SteamAppsFolders())
                {
                    string acf = Path.Combine(apps, $"appmanifest_{info.SteamAppId}.acf");
                    if (!File.Exists(acf)) continue;
                    var m = Regex.Match(File.ReadAllText(acf), "\"StateFlags\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase);
                    if (!m.Success || !int.TryParse(m.Groups[1].Value, out int flags)) return null;
                    // Flag di Steam: 2 aggiornamento richiesto, 4 installato, 32 file mancanti, 128 file danneggiati,
                    // 256 aggiornamento in corso, 512 in pausa, 1024 avviato
                    if ((flags & (32 | 128)) != 0) return Loc.Tr("File da riparare su Steam", "Files need repair on Steam");
                    if ((flags & (2 | 256 | 512 | 1024)) != 0) return Loc.Tr("Aggiornamento in attesa su Steam", "Update pending on Steam");
                    if ((flags & 4) == 0) return Loc.Tr("Installazione non completata", "Installation not finished");
                    return null;
                }
            }
            else if (info.EpicAppName != null && Directory.Exists(GameScanner.EpicManifests))
            {
                foreach (var file in Directory.EnumerateFiles(GameScanner.EpicManifests, "*.item"))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(file));
                    var root = doc.RootElement;
                    if (!root.TryGetProperty("AppName", out var n) || n.GetString() != info.EpicAppName) continue;
                    bool Flag(string p) => root.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.True;
                    if (Flag("bIsIncompleteInstall")) return Loc.Tr("Installazione non completata su Epic", "Installation not finished on Epic");
                    if (Flag("bNeedsValidation")) return Loc.Tr("Da verificare su Epic", "Needs verification on Epic");
                    return null;
                }
            }
        }
        catch { }
        return null;
    }

    private static string? SteamAppByFolder(string folder)
    {
        string full = Path.GetFullPath(folder).TrimEnd('\\');
        foreach (var apps in GameScanner.SteamAppsFolders())
        {
            string common = Path.Combine(apps, "common") + "\\";
            if (!full.StartsWith(common, StringComparison.OrdinalIgnoreCase)) continue;
            string dir = full[common.Length..].Split('\\')[0];
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                try
                {
                    string text = File.ReadAllText(acf);
                    var m = Regex.Match(text, "\"installdir\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
                    if (m.Success && m.Groups[1].Value.Replace(@"\\", @"\").Equals(dir, StringComparison.OrdinalIgnoreCase))
                        return Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"", RegexOptions.IgnoreCase) is { Success: true } id ? id.Groups[1].Value : null;
                }
                catch { }
            }
        }
        return null;
    }

    private static string? EpicAppByFolder(string folder)
    {
        if (!Directory.Exists(GameScanner.EpicManifests)) return null;
        string full = Path.GetFullPath(folder).TrimEnd('\\');
        foreach (var file in Directory.EnumerateFiles(GameScanner.EpicManifests, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                if (root.TryGetProperty("InstallLocation", out var loc) && loc.GetString() is { } l &&
                    Path.GetFullPath(l).TrimEnd('\\').Equals(full, StringComparison.OrdinalIgnoreCase) &&
                    root.TryGetProperty("AppName", out var n))
                    return n.GetString();
            }
            catch { }
        }
        return null;
    }

    public static bool SteamInstalled(string appId) =>
        GameScanner.SteamAppsFolders().Any(a => File.Exists(Path.Combine(a, $"appmanifest_{appId}.acf")));

    private static string? EpicFolder(string appName) => EpicManifest(appName, "InstallLocation");

    public static bool EpicInstalled(string appName) => EpicManifest(appName, "AppName") != null;

    /// <summary>
    /// Comando con cui avviare l'elemento tramite il suo negozio, quando è un semplice collegamento all'eseguibile
    /// di un gioco Steam o Epic (alcuni giochi, come GTA V, rifiutano l'avvio diretto). null se non serve.
    /// </summary>
    public static string? StoreLaunch(DockItem item)
    {
        if (!string.IsNullOrEmpty(item.Launch) || item.IsFolder) return null;
        var info = Locate(item);
        if (info.SteamAppId != null) return $"steam://rungameid/{info.SteamAppId}";
        if (info.EpicAppName != null &&
            EpicManifest(info.EpicAppName, "CatalogNamespace") is { Length: > 0 } ns &&
            EpicManifest(info.EpicAppName, "CatalogItemId") is { Length: > 0 } catalog)
            return $"com.epicgames.launcher://apps/{ns}%3A{catalog}%3A{info.EpicAppName}?action=launch&silent=true";
        return null;
    }

    private static string? EpicManifest(string appName, string property)
    {
        if (!Directory.Exists(GameScanner.EpicManifests)) return null;
        foreach (var file in Directory.EnumerateFiles(GameScanner.EpicManifests, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                if (root.TryGetProperty("AppName", out var n) && n.GetString() == appName &&
                    root.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String)
                    return v.GetString();
            }
            catch { }
        }
        return null;
    }

    private static readonly HashSet<string> LibraryFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "games", "common", "xboxgames", "epic games", "gog games", "gog galaxy", "program files", "program files (x86)"
    };

    /// <summary>
    /// Cartella del programma: la sottocartella di una cartella-libreria (D:\Games\Gioco, steamapps\common\Gioco,
    /// Program Files\Editore) che contiene l'eseguibile; altrimenti la cartella dell'eseguibile.
    /// </summary>
    private static string? FolderOf(string exe)
    {
        string? dir = Path.GetDirectoryName(exe);
        if (dir == null) return null;
        for (var d = new DirectoryInfo(dir); d.Parent != null; d = d.Parent)
        {
            if (LibraryFolders.Contains(d.Parent.Name)) return d.FullName;
        }
        return dir;
    }

    /// <summary>Cartelle che contengono molti programmi: non identificano un'installazione.</summary>
    public static bool IsGenericFolder(string folder)
    {
        string f = Path.GetFullPath(folder).TrimEnd('\\');
        if (Path.GetPathRoot(f)?.TrimEnd('\\').Equals(f, StringComparison.OrdinalIgnoreCase) == true) return true;
        if (Generic.Any(g => g.Equals(f, StringComparison.OrdinalIgnoreCase))) return true;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
        if (f.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return true;
        // Cartelle-libreria come D:\Games o steamapps\common
        string name = Path.GetFileName(f).ToLowerInvariant();
        return LibraryFolders.Contains(name) || name is "steamapps" or "programs";
    }

    private static readonly string[] Generic = BuildGeneric();

    private static string[] BuildGeneric()
    {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            local, Path.Combine(local, "Programs"), Path.Combine(local, "Temp")
        }.Where(g => g.Length > 0).Select(g => g.TrimEnd('\\')).ToArray();
    }

    // ------------------------------------------------------------------ Hydra

    private static List<FoundGame>? _hydra;
    private static DateTime _hydraTime;

    private static string? HydraExe(string text)
    {
        static (string, string)? Ids(string s) =>
            Regex.Match(s, @"hydralauncher://run\?(?=.*\bshop=([^&\s""]+))(?=.*\bobjectId=([^&\s""]+))", RegexOptions.IgnoreCase) is { Success: true } m
                ? (Uri.UnescapeDataString(m.Groups[1].Value), Uri.UnescapeDataString(m.Groups[2].Value))
                : null;

        if (Ids(text) is not { } wanted) return null;
        List<FoundGame> games;
        lock (Lock)
        {
            // Il database di Hydra viene letto al massimo una volta al minuto
            if (_hydra == null || DateTime.Now - _hydraTime > TimeSpan.FromMinutes(1))
            {
                _hydra = GameScanner.ScanHydra().ToList();
                _hydraTime = DateTime.Now;
            }
            games = _hydra;
        }
        return games.FirstOrDefault(g => g.Launch != null && Ids(g.Launch) == wanted)?.Exe;
    }
}
