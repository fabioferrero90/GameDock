using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace GameDock;

public sealed class FoundGame
{
    public required string Store { get; init; }
    public required string Name { get; init; }
    public required string InstallDir { get; init; }
    public string? Exe { get; init; }
    public string? Launch { get; init; }
    public string? Icon { get; set; } // può essere sostituita dall'icona di Steam nella finestra di scansione

    public DockItem ToDockItem() => new()
    {
        Kind = DockItemKind.App,
        Path = Exe ?? InstallDir,
        Name = Name,
        OriginalName = Name,
        Launch = Launch,
        Icon = Icon,
        DefaultIcon = Icon,
        Store = Store
    };
}

/// <summary>Trova i giochi installati da Steam, Epic Games, GOG, Xbox, EA app, Ubisoft Connect, Battle.net, Rockstar, Amazon Games e Hydra.</summary>
public static class GameScanner
{
    public const string Steam = "Steam", Epic = "Epic", Gog = "GOG", Xbox = "Xbox", Hydra = "Hydra",
        Ea = "EA", Ubisoft = "Ubisoft", BattleNet = "Battle.net", Rockstar = "Rockstar", Amazon = "Amazon";
    public static readonly string[] Stores = { Steam, Epic, Gog, Xbox, Ea, Ubisoft, BattleNet, Rockstar, Amazon, Hydra };

    public static List<FoundGame> ScanAll()
    {
        var games = new List<FoundGame>();
        foreach (var scan in new Func<IEnumerable<FoundGame>>[] { ScanSteam, ScanEpic, ScanGog, ScanXbox, ScanRegistered, ScanUbisoft, ScanRockstar, ScanHydra })
        {
            try { games.AddRange(scan()); }
            catch (Exception ex) { App.Log($"Scansione giochi: {ex.Message}"); }
        }

        // Lo stesso gioco può comparire due volte (es. nel registro e nel suo negozio): vale il primo trovato
        var dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        games.RemoveAll(g => g.Store != Hydra && !dirs.Add(g.InstallDir.TrimEnd('\\')));

        // Hydra può puntare a giochi installati da Steam/Xbox: in quel caso vale il negozio originale
        var storeDirs = games.Where(g => g.Store != Hydra).Select(g => g.InstallDir.TrimEnd('\\') + "\\").ToList();
        games.RemoveAll(g => g.Store == Hydra && g.Exe != null &&
                             storeDirs.Any(d => g.Exe.StartsWith(d, StringComparison.OrdinalIgnoreCase)));

        return games
            .OrderBy(g => Array.IndexOf(Stores, g.Store))
            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    // ------------------------------------------------------------------ Steam

    // Componenti e programmi che Steam installa come "app" ma non sono giochi
    private static readonly HashSet<string> SteamToolIds = new()
    {
        "228980", "1070560", "1391110", "1628350", "1493710", "2180100", "250820", "1826330", "961940",
        "1054830", "1113280", "1245040", "1420170", "1580130", "1887720", "2348590", "2805730",
        "1812620", // DSX (driver per il controller DualSense)
        "431960"   // Wallpaper Engine
    };

    /// <summary>Cartelle "steamapps" di tutte le librerie di Steam.</summary>
    public static List<string> SteamAppsFolders()
    {
        var result = new List<string>();
        string? steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                        ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        if (string.IsNullOrEmpty(steam)) return result;
        steam = Path.GetFullPath(steam.Replace('/', '\\'));

        var libraries = new List<string> { steam };
        string vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(vdf))
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string apps = Path.Combine(lib, "steamapps");
            if (Directory.Exists(apps)) result.Add(apps);
        }
        return result;
    }

    public static readonly string EpicManifests = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Epic", "EpicGamesLauncher", "Data", "Manifests");

    private static IEnumerable<FoundGame> ScanSteam()
    {
        var seen = new HashSet<string>();
        foreach (var apps in SteamAppsFolders())
        {
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(acf); } catch { continue; }

                string? id = AcfValue(text, "appid"), name = AcfValue(text, "name"), dir = AcfValue(text, "installdir");
                if (id == null || name == null || dir == null || !seen.Add(id) || SteamToolIds.Contains(id)) continue;
                if (int.TryParse(AcfValue(text, "StateFlags"), out int state) && (state & 4) == 0) continue; // non installato del tutto
                if (name.StartsWith("Proton ", StringComparison.OrdinalIgnoreCase) ||
                    name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase)) continue;

                string installDir = Path.Combine(apps, "common", dir);
                if (!Directory.Exists(installDir)) continue;

                yield return new FoundGame
                {
                    Store = Steam,
                    Name = name,
                    InstallDir = installDir,
                    Exe = FindMainExe(installDir, name),
                    Launch = $"steam://rungameid/{id}"
                };
            }
        }
    }

    private static string? AcfValue(string text, string key)
    {
        var m = Regex.Match(text, $"\"{key}\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Replace(@"\\", @"\") : null;
    }

    // ------------------------------------------------------------------ Epic Games

    private static IEnumerable<FoundGame> ScanEpic()
    {
        string manifests = EpicManifests;
        if (!Directory.Exists(manifests)) yield break;

        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            FoundGame? game = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                string Str(string p) => root.TryGetProperty(p, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

                bool isGame = root.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array &&
                              cats.EnumerateArray().Any(c => c.GetString() == "games");
                string name = Str("DisplayName"), dir = Str("InstallLocation"), exe = Str("LaunchExecutable");
                if (isGame && name.Length > 0 && Directory.Exists(dir))
                {
                    string exePath = exe.Length > 0 ? Path.Combine(dir, exe.Replace('/', '\\')) : "";
                    string id = $"{Str("CatalogNamespace")}%3A{Str("CatalogItemId")}%3A{Str("AppName")}";
                    game = new FoundGame
                    {
                        Store = Epic,
                        Name = name,
                        InstallDir = dir,
                        Exe = File.Exists(exePath) ? exePath : FindMainExe(dir, name),
                        Launch = $"com.epicgames.launcher://apps/{id}?action=launch&silent=true"
                    };
                }
            }
            catch { }
            if (game != null) yield return game;
        }
    }

    // ------------------------------------------------------------------ GOG

    private static IEnumerable<FoundGame> ScanGog()
    {
        foreach (var keyPath in new[] { @"SOFTWARE\WOW6432Node\GOG.com\Games", @"SOFTWARE\GOG.com\Games" })
        {
            using var key = Registry.LocalMachine.OpenSubKey(keyPath);
            if (key == null) continue;
            foreach (var sub in key.GetSubKeyNames())
            {
                using var g = key.OpenSubKey(sub);
                if (g == null) continue;
                string name = g.GetValue("gameName") as string ?? "";
                string dir = g.GetValue("path") as string ?? "";
                string exe = g.GetValue("exe") as string ?? "";
                if (name.Length == 0 || !Directory.Exists(dir)) continue;
                if (g.GetValue("dependsOn") is string dep && dep.Length > 0) continue; // DLC

                // I giochi GOG sono senza DRM: si avviano direttamente dal loro eseguibile
                yield return new FoundGame
                {
                    Store = Gog,
                    Name = name,
                    InstallDir = dir,
                    Exe = File.Exists(exe) ? exe : FindMainExe(dir, name)
                };
            }
        }
    }

    // ------------------------------------------------------------------ Xbox / Microsoft Store

    private static IEnumerable<FoundGame> ScanXbox()
    {
        var roots = new List<string>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                string marker = Path.Combine(drive.RootDirectory.FullName, ".GamingRoot");
                if (!File.Exists(marker)) continue;
                // .GamingRoot: intestazione di 8 byte seguita dal nome della cartella in UTF-16
                var bytes = File.ReadAllBytes(marker);
                if (bytes.Length <= 8) continue;
                string folder = Encoding.Unicode.GetString(bytes, 8, bytes.Length - 8).Split('\0')[0].Trim();
                if (folder.Length > 0) roots.Add(Path.Combine(drive.RootDirectory.FullName, folder));
            }
            catch { }
        }

        foreach (var root in roots.Where(Directory.Exists))
        {
            foreach (var gameDir in Directory.EnumerateDirectories(root))
            {
                string content = Path.Combine(gameDir, "Content");
                string config = Path.Combine(content, "MicrosoftGame.config");
                if (!File.Exists(config)) continue;

                FoundGame? game = null;
                try
                {
                    var xml = XDocument.Load(config);
                    XElement? El(string n) => xml.Descendants().FirstOrDefault(e => e.Name.LocalName == n);
                    var identity = El("Identity");
                    var executable = El("Executable");
                    var visuals = El("ShellVisuals");
                    string? idName = identity?.Attribute("Name")?.Value;
                    string? publisher = identity?.Attribute("Publisher")?.Value;
                    string? appId = executable?.Attribute("Id")?.Value;
                    if (idName == null || publisher == null || appId == null) continue;

                    string name = executable?.Attribute("OverrideDisplayName")?.Value
                                  ?? visuals?.Attribute("DefaultDisplayName")?.Value
                                  ?? Path.GetFileName(gameDir);
                    if (name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) name = Path.GetFileName(gameDir);

                    string? exe = executable?.Attribute("Name")?.Value is { } en ? Path.Combine(content, en) : null;
                    string? logo = new[] { "Square150x150Logo", "StoreLogo", "Square44x44Logo" }
                        .Select(a => visuals?.Attribute(a)?.Value)
                        .Where(v => v != null)
                        .Select(v => ResolveLogo(content, v!))
                        .Where(p => p != null)
                        .OrderByDescending(p => new FileInfo(p!).Length)
                        .FirstOrDefault();

                    game = new FoundGame
                    {
                        Store = Xbox,
                        Name = name,
                        InstallDir = gameDir,
                        Exe = exe != null && File.Exists(exe) ? exe : null,
                        Launch = $@"shell:AppsFolder\{idName}_{PublisherId(publisher)}!{appId}",
                        Icon = logo
                    };
                }
                catch { }
                if (game != null) yield return game;
            }
        }
    }

    /// <summary>I loghi dei pacchetti possono esistere solo come varianti "Logo.scale-200.png": prende la più grande.</summary>
    private static string? ResolveLogo(string content, string relative)
    {
        string path = Path.Combine(content, relative);
        if (File.Exists(path)) return path;
        string? dir = Path.GetDirectoryName(path);
        if (dir == null || !Directory.Exists(dir)) return null;
        string stem = Path.GetFileNameWithoutExtension(path);
        return Directory.EnumerateFiles(dir, stem + ".*" + Path.GetExtension(path))
            .OrderByDescending(f => new FileInfo(f).Length)
            .FirstOrDefault();
    }

    /// <summary>
    /// Identificativo dell'editore usato nel PackageFamilyName: primi 8 byte dello SHA-256 del nome
    /// (UTF-16) codificati in base32 Crockford, 13 caratteri.
    /// </summary>
    public static string PublisherId(string publisher)
    {
        byte[] hash = SHA256.HashData(Encoding.Unicode.GetBytes(publisher));
        ulong value = 0;
        for (int i = 0; i < 8; i++) value = (value << 8) | hash[i];
        const string alphabet = "0123456789abcdefghjkmnpqrstvwxyz";
        var sb = new StringBuilder(13);
        // 64 bit + 1 bit di riempimento = 65 bit = 13 gruppi da 5
        for (int i = 0; i < 13; i++)
        {
            int shift = 64 - 5 * (i + 1);
            int index = shift >= 0 ? (int)((value >> shift) & 0x1F) : (int)((value << -shift) & 0x1F);
            sb.Append(alphabet[index]);
        }
        return sb.ToString();
    }

    // ------------------------------------------------------------------ EA app, Battle.net, Amazon Games

    /// <summary>
    /// Questi launcher registrano ogni gioco tra le app installate di Windows, con un programma di
    /// disinstallazione riconoscibile: EAInstaller, Blizzard Uninstaller, Amazon Game Remover.
    /// </summary>
    private static IEnumerable<FoundGame> ScanRegistered()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall");
            if (root == null) continue;
            foreach (var sub in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(sub);
                string name = key?.GetValue("DisplayName") as string ?? "";
                string dir = (key?.GetValue("InstallLocation") as string ?? "").Trim('"', ' ');
                string un = key?.GetValue("UninstallString") as string ?? "";
                if (name.Length == 0 || dir.Length == 0 || !Directory.Exists(dir) || !seen.Add(dir.TrimEnd('\\'))) continue;

                string? store = null, launch = null;
                if (un.Contains("EAInstaller", StringComparison.OrdinalIgnoreCase)) store = Ea;
                else if (un.Contains("Blizzard Uninstaller", StringComparison.OrdinalIgnoreCase))
                {
                    var uid = Regex.Match(un, @"--uid=([a-z0-9]+)", RegexOptions.IgnoreCase);
                    if (!uid.Success || uid.Groups[1].Value.Equals("battle", StringComparison.OrdinalIgnoreCase)) continue;
                    store = BattleNet;
                    if (BattleNetCodes.TryGetValue(uid.Groups[1].Value, out var code)) launch = $"battlenet://{code}";
                }
                else if (un.Contains("Amazon Game Remover", StringComparison.OrdinalIgnoreCase))
                {
                    var id = Regex.Match(un, @"-p\s+""?([^""\s]+)");
                    if (!id.Success) continue;
                    store = Amazon;
                    launch = $"amazon-games://play/{id.Groups[1].Value}";
                }
                if (store == null) continue;

                yield return new FoundGame { Store = store, Name = name, InstallDir = dir, Exe = FindMainExe(dir, name), Launch = launch };
            }
        }
    }

    /// <summary>Codici con cui Battle.net avvia i suoi giochi (battlenet://codice), dall'identificativo di installazione.</summary>
    private static readonly Dictionary<string, string> BattleNetCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["diablo3"] = "D3", ["fenris"] = "Fen", ["wow"] = "WoW", ["wow_classic"] = "WoWC", ["prometheus"] = "Pro",
        ["hs_beta"] = "WTCG", ["heroes"] = "Hero", ["s2"] = "S2", ["s1"] = "S1", ["w3"] = "W3", ["osi"] = "OSI",
        ["odin"] = "ODIN", ["viper"] = "VIPR", ["lazarus"] = "LAZR", ["zeus"] = "ZEUS", ["fore"] = "FORE", ["auks"] = "AUKS",
        ["anbs"] = "ANBS", ["rtro"] = "RTRO", ["wlby"] = "WLBY", ["gryphon"] = "GRY"
    };

    // ------------------------------------------------------------------ Ubisoft Connect

    private static IEnumerable<FoundGame> ScanUbisoft()
    {
        using var installs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Ubisoft\Launcher\Installs");
        if (installs == null) yield break;
        foreach (var id in installs.GetSubKeyNames())
        {
            using var key = installs.OpenSubKey(id);
            string dir = (key?.GetValue("InstallDir") as string ?? "").Replace('/', '\\').TrimEnd('\\');
            if (dir.Length == 0 || !Directory.Exists(dir)) continue;
            // Il nome è nella voce "Uplay Install <id>" delle app installate
            string name = Registry.GetValue($@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Uplay Install {id}",
                              "DisplayName", null) as string ?? Path.GetFileName(dir);
            yield return new FoundGame
            {
                Store = Ubisoft,
                Name = name,
                InstallDir = dir,
                Exe = FindMainExe(dir, name),
                Launch = $"uplay://launch/{id}/0"
            };
        }
    }

    // ------------------------------------------------------------------ Rockstar Games Launcher

    private static IEnumerable<FoundGame> ScanRockstar()
    {
        using var root = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Rockstar Games");
        if (root == null) yield break;
        foreach (var title in root.GetSubKeyNames())
        {
            if (title is "Launcher" or "Rockstar Games Social Club") continue;
            using var key = root.OpenSubKey(title);
            // Solo i giochi installati col launcher di Rockstar (quelli di Steam/Epic hanno InstallFolderSteam/Epic)
            string dir = (key?.GetValue("InstallFolder") as string ?? "").TrimEnd('\\');
            if (dir.Length == 0 || !Directory.Exists(dir)) continue;
            yield return new FoundGame { Store = Rockstar, Name = title, InstallDir = dir, Exe = FindMainExe(dir, title) };
        }
    }

    // ------------------------------------------------------------------ Hydra Launcher

    /// <summary>
    /// Hydra Neo e Hydra classico salvano la libreria in LevelDB: ogni gioco è
    /// sotto la chiave "!games!&lt;negozio&gt;:&lt;id&gt;" con titolo ed eseguibile scelto dall'utente.
    /// </summary>
    public static IEnumerable<FoundGame> ScanHydra()
    {
        string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        string legacy = Path.Combine(roaming, "hydralauncher");
        string neo = Path.Combine(roaming, "hydralauncher-native");
        // Non unire le due librerie: il vecchio database conserva anche giochi rimossi dopo la migrazione.
        string root = File.Exists(Path.Combine(neo, "hydra-db", "CURRENT")) ? neo : legacy;
        string db = Path.Combine(root, "hydra-db");
        if (!Directory.Exists(db)) yield break;

        var entries = LevelDbReader.ReadAll(db);
        var titles = new Dictionary<string, string>(); // titoli presenti in altre tabelle (es. asset dei negozi)
        foreach (var (key, value) in entries)
        {
            int sep = key.LastIndexOf('!');
            if (sep < 0 || key.StartsWith("!games!")) continue;
            string id = key[(sep + 1)..];
            if (!titles.ContainsKey(id) && JsonString(value, "title") is { Length: > 0 } t) titles[id] = t;
        }

        foreach (var (key, value) in entries)
        {
            if (!key.StartsWith("!games!")) continue;
            FoundGame? game = null;
            try
            {
                using var doc = JsonDocument.Parse(value);
                var json = doc.RootElement;
                if (json.TryGetProperty("isDeleted", out var del) && del.ValueKind == JsonValueKind.True) continue;
                string? exe = json.TryGetProperty("executablePath", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) continue;

                string id = key["!games!".Length..];
                int colon = id.IndexOf(':');
                string shop = JsonString(value, "shop") ?? (colon > 0 ? id[..colon] : "custom");
                string objectId = JsonString(value, "objectId") ?? (colon > 0 ? id[(colon + 1)..] : id);
                string name = JsonString(value, "title") is { Length: > 0 } t ? t
                    : titles.GetValueOrDefault(id) ?? Path.GetFileNameWithoutExtension(exe);

                // Icona generata da Hydra per i suoi collegamenti, se esiste
                string? icon = null;
                foreach (string folder in new[] { root, legacy }.Distinct())
                {
                    string assets = Path.Combine(folder, "Assets", $"{shop}-{objectId}");
                    if (!Directory.Exists(assets)) continue;
                    icon = Directory.EnumerateFiles(assets, "icon*.ico")
                        .OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
                    if (icon != null) break;
                }

                game = new FoundGame
                {
                    Store = Hydra,
                    Name = name,
                    InstallDir = GameFolderOf(exe),
                    Exe = exe,
                    Launch = $"hydralauncher://run?shop={Uri.EscapeDataString(shop)}&objectId={Uri.EscapeDataString(objectId)}",
                    Icon = icon
                };
            }
            catch { }
            if (game != null) yield return game;
        }
    }

    private static string? JsonString(byte[] json, string property)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object &&
                   doc.RootElement.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
        }
        catch { return null; }
    }

    private static readonly HashSet<string> LibraryFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "games", "common", "xboxgames", "epic games", "gog games", "program files", "program files (x86)"
    };

    /// <summary>Cartella principale del gioco: risale dall'eseguibile fino alla cartella-libreria (C:\Games, steamapps\common...).</summary>
    private static string GameFolderOf(string exe)
    {
        var dir = new DirectoryInfo(Path.GetDirectoryName(exe)!);
        for (var d = dir; d.Parent != null; d = d.Parent)
        {
            if (d.Parent.Parent == null || LibraryFolders.Contains(d.Parent.Name)) return d.FullName;
        }
        return dir.FullName;
    }

    // ------------------------------------------------------------------ eseguibile principale

    private static readonly string[] SkipDirs =
    {
        "redist", "_commonredist", "commonredist", "directx", "vcredist", "support", "installer", "__installer",
        "easyanticheat", "battleye", "thirdparty", "prereqs", "_redist", "dotnet", "crashreport"
    };

    private static readonly string[] SkipExe =
    {
        "unins", "crash", "report", "redist", "setup", "install", "helper", "prereq", "dxweb", "vc_",
        "cef", "webengine", "anticheat", "eac", "battleye", "updater", "patcher", "uploader", "touchup", "cleanup"
    };

    /// <summary>Indovina l'eseguibile del gioco (serve solo per l'icona): nome simile al gioco, poca profondità, dimensione.</summary>
    public static string? FindMainExe(string dir, string gameName)
    {
        string target = Normalize(gameName);
        string? best = null;
        double bestScore = double.MinValue;

        void Visit(string folder, int depth)
        {
            if (depth > 3) return;
            IEnumerable<string> files;
            try { files = Directory.EnumerateFiles(folder, "*.exe").ToList(); } catch { return; }
            foreach (var exe in files)
            {
                string file = Path.GetFileNameWithoutExtension(exe).ToLowerInvariant();
                if (SkipExe.Any(file.Contains)) continue;
                double score = -12 * depth;
                string n = Normalize(file.Replace("-win64-shipping", "").Replace("_x64", "").Replace("x64", ""));
                if (n.Length > 1 && (target.Contains(n) || n.Contains(target))) score += 100;
                try { score += Math.Log10(Math.Max(1, new FileInfo(exe).Length)) * 4; } catch { }
                if (score > bestScore) { bestScore = score; best = exe; }
            }
            IEnumerable<string> subs;
            try { subs = Directory.EnumerateDirectories(folder).ToList(); } catch { return; }
            foreach (var sub in subs)
            {
                string name = Path.GetFileName(sub).ToLowerInvariant();
                if (SkipDirs.Any(name.Contains)) continue;
                Visit(sub, depth + 1);
            }
        }

        Visit(dir, 0);
        return best;
    }

    private static string Normalize(string s) => Names.Normalize(s);

    // ------------------------------------------------------------------ confronto con la dock

    /// <summary>
    /// Gioco già presente: stesso comando di avvio, un elemento che punta nella sua cartella, oppure un
    /// collegamento .lnk verso la cartella o verso un launcher con l'URI del gioco (es. collegamenti di Hydra).
    /// </summary>
    public static bool IsInDock(FoundGame game, IEnumerable<DockItem> items)
    {
        string dir = game.InstallDir.TrimEnd('\\') + "\\";
        foreach (var i in items)
        {
            if (i.Kind != DockItemKind.App) continue;
            if (!string.IsNullOrEmpty(i.Launch) && string.Equals(i.Launch, game.Launch, StringComparison.OrdinalIgnoreCase)) return true;
            if (!string.IsNullOrEmpty(i.Path) && i.Path.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) return true;
            if (game.Exe != null && string.Equals(i.Path, game.Exe, StringComparison.OrdinalIgnoreCase)) return true;
            if (ShellLink.Read(i.Path) is { } link &&
                (link.Target.StartsWith(dir, StringComparison.OrdinalIgnoreCase) ||
                 (!string.IsNullOrEmpty(game.Launch) && link.Arguments.Contains(game.Launch, StringComparison.OrdinalIgnoreCase))))
                return true;
        }
        return false;
    }

    /// <summary>Chiave stabile di un gioco, usata per ricordare quelli rimossi a mano.</summary>
    public static string Key(FoundGame game) => game.Launch ?? game.Exe ?? game.InstallDir;
}
