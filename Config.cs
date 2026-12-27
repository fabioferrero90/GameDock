using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace GameDock;

public enum DockEdge { Bottom, Top, Left, Right }

public enum DockItemKind { App, Divider }

public class DockItem
{
    public DockItemKind Kind { get; set; }
    public string Path { get; set; } = "";
    public string Name { get; set; } = "";

    // Facoltativi, usati dai giochi trovati con la scansione dei negozi
    public string? Launch { get; set; }        // URI/comando di avvio (es. steam://rungameid/...)
    public string? Icon { get; set; }          // immagine o file da cui prendere l'icona, al posto di Path
    public string? Store { get; set; }         // Steam, Epic, GOG, Xbox, EA, Ubisoft, Battle.net, Rockstar, Amazon, Hydra
    public string? OriginalName { get; set; }  // nome da ripristinare con "Rinomina"
    public string? CustomCover { get; set; }
    public string? DefaultIcon { get; set; }   // icona da ripristinare con "Ripristina icona originale"

    // Tempo di gioco misurato da GameDock mentre l'elemento è in esecuzione
    public long PlaySeconds { get; set; }
    public DateTime? LastPlayed { get; set; }

    // Cartella: un'icona della dock che contiene altri elementi (si apre a riquadro al clic)
    public List<DockItem>? Children { get; set; }

    [JsonIgnore] public bool IsFolder => Children != null;
    [JsonIgnore] public string IconSource => string.IsNullOrEmpty(Icon) ? Path : Icon;

    public static DockItem Folder(string name) => new() { Kind = DockItemKind.App, Name = name, OriginalName = name, Children = new() };

    /// <summary>L'elemento, o i suoi elementi se è una cartella.</summary>
    [JsonIgnore] public IEnumerable<DockItem> Apps =>
        Kind != DockItemKind.App ? Array.Empty<DockItem>() : IsFolder ? Children! : new[] { this };

    public static DockItem Divider() => new() { Kind = DockItemKind.Divider };

    public static DockItem FromPath(string path)
    {
        string name;
        if (Directory.Exists(path))
        {
            name = new DirectoryInfo(path).Name;
        }
        else
        {
            string ext = System.IO.Path.GetExtension(path).ToLowerInvariant();
            name = ext is ".lnk" or ".url" or ".exe" or ".appref-ms" or ".bat" or ".cmd"
                ? System.IO.Path.GetFileNameWithoutExtension(path)
                : System.IO.Path.GetFileName(path);

            if (ext == ".exe")
            {
                try
                {
                    string? desc = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
                    if (!string.IsNullOrEmpty(desc) && desc.Length <= 40) name = desc;
                }
                catch { }
            }
        }
        return new DockItem { Kind = DockItemKind.App, Path = path, Name = name };
    }
}

public class DockConfig
{
    public DockEdge Edge { get; set; } = DockEdge.Bottom;
    public double IconSize { get; set; } = 52;
    public bool Magnification { get; set; } = true;
    public bool AutoHide { get; set; } = true;
    public bool HideOnFullscreen { get; set; } = true;
    // true per le configurazioni già esistenti; false solo per quella creata al primo avvio
    public bool OnboardingCompleted { get; set; } = true;
    public string? Language { get; set; }             // "it" o "en"; null = lingua di Windows
    public bool GamePreview { get; set; } = true;     // anteprima del gioco al passaggio prolungato del mouse
    // Aspetto
    public string Theme { get; set; } = "Graphite";   // colore della mensola
    public double ShelfOpacity { get; set; } = 0.65;
    public string Accent { get; set; } = "White";      // indicatore e puntini "in esecuzione"
    public bool Hotkey { get; set; } = true;          // Ctrl+Alt+G richiama la dock con la ricerca
    public string? Monitor { get; set; }              // nome del dispositivo (es. \\.\DISPLAY2); null = schermo principale

    // Aggiornamenti dell'app
    public bool CheckForUpdates { get; set; } = true;
    public string? SkippedVersion { get; set; }
    public DateTime? LastUpdateCheck { get; set; }
    public string? LastRunVersion { get; set; }        // per mostrare le novità una volta dopo un aggiornamento

    // Aggiunta automatica dei giochi appena installati (attivabile)
    public bool AutoAddGames { get; set; }
    public List<string> IgnoredGames { get; set; } = new(); // giochi rimossi a mano: non vengono riaggiunti
    public List<DockItem> Items { get; set; } = new();

    /// <summary>Tutti i programmi e giochi, compresi quelli dentro le cartelle.</summary>
    [JsonIgnore] public IEnumerable<DockItem> AllApps => Items.SelectMany(i => i.Apps);
}

public static class ConfigStore
{
    // In Documenti e non in AppData: se GameDock viene avviato da un'app pacchettizzata (MSIX), Windows
    // reindirizza le scritture in AppData in una copia privata del pacchetto, e all'avvio successivo
    // "normale" la configurazione sembrerebbe sparita. Documenti non viene mai virtualizzato.
    public static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "GameDock");

    private static readonly string FilePath = Path.Combine(Folder, "config.json");

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private static readonly string BackupPath = FilePath + ".bak";

    public static DockConfig Load()
    {
        if (!File.Exists(FilePath) && !File.Exists(BackupPath)) MigrateLegacy();

        foreach (var path in new[] { FilePath, BackupPath })
        {
            try
            {
                if (File.Exists(path) &&
                    JsonSerializer.Deserialize<DockConfig>(File.ReadAllText(path), Options) is { } loaded)
                    return loaded;
            }
            catch { }
        }

        // Un file illeggibile non viene mai sovrascritto: lo mettiamo da parte prima di ripartire da zero
        try
        {
            if (File.Exists(FilePath))
                File.Copy(FilePath, Path.Combine(Folder, $"config.corrotto-{DateTime.Now:yyyyMMdd-HHmmss}.json"), true);
        }
        catch { }

        var config = new DockConfig { OnboardingCompleted = false };
        string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        if (File.Exists(explorer))
            config.Items.Add(new DockItem { Kind = DockItemKind.App, Path = explorer, Name = Loc.Tr("Esplora file", "File Explorer") });
        return config;
    }

    /// <summary>
    /// Recupera la configurazione dalle posizioni usate dalle versioni precedenti: %AppData%\GameDock
    /// e le sue copie virtualizzate dentro i pacchetti MSIX (%LocalAppData%\Packages\*\LocalCache\Roaming\GameDock).
    /// Sceglie quella con più elementi (a parità, la più recente) e porta con sé anche i collegamenti web.
    /// </summary>
    private static void MigrateLegacy()
    {
        var candidates = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameDock")
        };
        try
        {
            string packages = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Packages");
            if (Directory.Exists(packages))
                foreach (var pkg in Directory.EnumerateDirectories(packages))
                    candidates.Add(Path.Combine(pkg, "LocalCache", "Roaming", "GameDock"));
        }
        catch { }

        string? bestFolder = null, bestFile = null;
        int bestCount = -1;
        DateTime bestTime = DateTime.MinValue;
        foreach (var folder in candidates)
        {
            foreach (var name in new[] { "config.json", "config.json.bak" })
            {
                try
                {
                    string file = Path.Combine(folder, name);
                    if (!File.Exists(file)) continue;
                    if (JsonSerializer.Deserialize<DockConfig>(File.ReadAllText(file), Options) is not { } cfg) continue;
                    DateTime time = File.GetLastWriteTime(file);
                    if (cfg.Items.Count > bestCount || (cfg.Items.Count == bestCount && time > bestTime))
                    {
                        bestFolder = folder; bestFile = file; bestCount = cfg.Items.Count; bestTime = time;
                    }
                }
                catch { }
            }
        }
        if (bestFile == null || bestFolder == null) return;

        try
        {
            Directory.CreateDirectory(Folder);
            string text = File.ReadAllText(bestFile);

            string oldLinks = Path.Combine(bestFolder, "Links");
            string newLinks = Path.Combine(Folder, "Links");
            if (Directory.Exists(oldLinks))
            {
                Directory.CreateDirectory(newLinks);
                foreach (var f in Directory.EnumerateFiles(oldLinks))
                {
                    try { File.Copy(f, Path.Combine(newLinks, Path.GetFileName(f)), false); } catch { }
                }
                // I percorsi dei collegamenti web nella configurazione puntano alla vecchia cartella
                text = text.Replace(JsonEncodedText.Encode(oldLinks).ToString(), JsonEncodedText.Encode(newLinks).ToString(),
                    StringComparison.OrdinalIgnoreCase);
            }

            File.WriteAllText(FilePath, text);
            File.AppendAllText(Path.Combine(Folder, "gamedock.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Configurazione recuperata da {bestFile} ({bestCount} elementi)\n");
        }
        catch { }
    }

    public static void Save(DockConfig config)
    {
        try
        {
            // Scrittura atomica: file temporaneo + sostituzione, con copia di riserva della versione precedente
            Directory.CreateDirectory(Folder);
            string temp = FilePath + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(config, Options));
            if (File.Exists(FilePath)) File.Replace(temp, FilePath, BackupPath);
            else File.Move(temp, FilePath);
        }
        catch { }
    }
}

public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "GameDock";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) != null;
        }
    }

    public static void Set(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
        if (enabled) key.SetValue(ValueName, $"\"{Environment.ProcessPath}\"");
        else key.DeleteValue(ValueName, false);
    }
}
