using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GameDock;

/// <summary>Come disinstallare un elemento della dock e come capire che è stato rimosso.</summary>
internal sealed class UninstallPlan
{
    /// <summary>Cosa succede dopo la conferma, da mostrare all'utente.</summary>
    public required string Description { get; init; }
    public required Action Start { get; init; }
    /// <summary>true quando il gioco non è più installato (controllato periodicamente, fuori dal thread della UI).</summary>
    public required Func<bool> IsGone { get; init; }
    /// <summary>true se la disinstallazione sposta la cartella nel Cestino (lo fa GameDock, non un programma esterno).</summary>
    public bool Recycles { get; init; }
}

/// <summary>
/// Disinstallazione dei giochi: Steam con il suo comando, Epic e Xbox aprendo la pagina del gioco, tutto il resto
/// (GOG, Hydra, programmi installati) con il programma di disinstallazione registrato in Windows.
/// </summary>
internal static class GameUninstaller
{
    public static UninstallPlan? Plan(DockItem item, IEnumerable<DockItem>? dockItems = null)
    {
        if (item.Kind != DockItemKind.App) return null;
        try
        {
            var info = GameLocator.Locate(item);
            Func<bool> pathGone = PathGone(info.Target ?? item.Path);

            if (info.SteamAppId != null) return SteamPlan(info.SteamAppId, pathGone);
            if (info.EpicAppName != null) return EpicPlan(info.EpicAppName, pathGone);
            if (info.XboxFamily != null) return XboxPlan(info.XboxFamily, pathGone);

            // Programmi e giochi installati in una cartella: si cerca il loro programma di disinstallazione
            string file = info.Target ?? item.Path;
            if (GameLocator.IsShortcut(file) || !(File.Exists(file) || Directory.Exists(file))) return null;
            string dir = Directory.Exists(file) ? file : Path.GetDirectoryName(file)!;

            if (FindRegistered(dir) is { } entry)
                return new UninstallPlan
                {
                    Description = Loc.Tr($"Verrà avviato il programma di disinstallazione di \"{entry.Name}\".",
                                         $"The uninstaller of \"{entry.Name}\" will be started."),
                    Start = () => RunCommand(entry.Command),
                    IsGone = () => pathGone() || !IsRegistered(entry.KeyPath)
                };

            if (FindLocalUninstaller(dir) is { } exe)
                return new UninstallPlan
                {
                    Description = Loc.Tr($"Verrà avviato {Path.GetFileName(exe)} dalla cartella del gioco.",
                                         $"{Path.GetFileName(exe)} will be started from the game folder."),
                    Start = () => Start(exe),
                    IsGone = pathGone
                };

            // Nessun programma di disinstallazione (es. giochi copiati in una cartella): la cartella va nel Cestino
            if (info.Folder is { } folder && Directory.Exists(folder) && IsSafeToRecycle(folder, item, dockItems))
                return new UninstallPlan
                {
                    Description = Loc.Tr($"Non c'è un programma di disinstallazione: la cartella del gioco verrà spostata nel Cestino.\n\n{folder}\n\nSe serve, puoi ripristinarla dal Cestino.",
                                         $"There's no uninstaller: the game folder will be moved to the Recycle Bin.\n\n{folder}\n\nYou can restore it from the Recycle Bin if needed."),
                    Start = () => Recycle(folder),
                    IsGone = () => !Directory.Exists(folder),
                    Recycles = true
                };
        }
        catch (Exception ex) { App.Log($"Disinstallazione: {ex.Message}"); }
        return null;
    }

    /// <summary>
    /// Solo la cartella di un singolo gioco: non generica (Program Files, Giochi, Documenti...), almeno due livelli
    /// sotto la radice del disco, e senza altri elementi della dock dentro.
    /// </summary>
    private static bool IsSafeToRecycle(string folder, DockItem item, IEnumerable<DockItem>? dockItems)
    {
        string full = Path.GetFullPath(folder).TrimEnd('\\');
        if (GameLocator.IsGenericFolder(full)) return false;
        if (full.Split('\\', StringSplitOptions.RemoveEmptyEntries).Length < 2) return false;
        string prefix = full + "\\";
        foreach (var other in dockItems ?? Array.Empty<DockItem>())
        {
            if (other == item || other.Kind != DockItemKind.App || other.IsFolder) continue;
            var o = GameLocator.Locate(other);
            string? p = o.Target ?? (GameLocator.IsShortcut(other.Path) ? null : other.Path);
            if (p != null && p.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
        }
        return true;
    }

    /// <summary>Sposta la cartella nel Cestino con la finestra di avanzamento di Windows (in un thread a parte).</summary>
    private static void Recycle(string folder)
    {
        var thread = new System.Threading.Thread(() =>
        {
            var op = new Native.SHFILEOPSTRUCT
            {
                wFunc = Native.FO_DELETE,
                pFrom = folder + "\0\0",
                fFlags = Native.FOF_ALLOWUNDO | Native.FOF_NOCONFIRMATION | Native.FOF_WANTNUKEWARNING
            };
            int result = Native.SHFileOperation(ref op);
            App.Log($"Cartella spostata nel Cestino: {folder} (esito {result}{(op.fAnyOperationsAborted ? ", annullato" : "")})");
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
    }

    // ------------------------------------------------------------------ negozi

    private static UninstallPlan SteamPlan(string appId, Func<bool> pathGone) => new()
    {
        Description = Loc.Tr("Steam ti chiederà di confermare la disinstallazione.", "Steam will ask you to confirm the uninstall."),
        Start = () => Start($"steam://uninstall/{appId}"),
        IsGone = () => pathGone() || !GameLocator.SteamInstalled(appId)
    };

    private static UninstallPlan EpicPlan(string appName, Func<bool> pathGone) => new()
    {
        Description = Loc.Tr("Si aprirà la libreria di Epic Games: clicca \"⋯\" sul gioco e scegli Disinstalla.",
                             "The Epic Games library will open: click \"⋯\" on the game and choose Uninstall."),
        Start = () => Start("com.epicgames.launcher://library"),
        IsGone = () => pathGone() || !GameLocator.EpicInstalled(appName)
    };

    private static UninstallPlan XboxPlan(string familyName, Func<bool> pathGone) => new()
    {
        Description = Loc.Tr("Si aprirà la pagina del gioco nelle Impostazioni di Windows: scegli Disinstalla.",
                             "The game's page in Windows Settings will open: choose Uninstall."),
        Start = () => Start($"ms-settings:appsfeatures-app?{familyName}"),
        IsGone = pathGone
    };

    // ------------------------------------------------------------------ programmi registrati in Windows

    private sealed record Registered(string Name, string Command, string KeyPath, string Folder);

    private static readonly (RegistryHive Hive, RegistryView View)[] Roots =
    {
        (RegistryHive.CurrentUser, RegistryView.Default),
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32)
    };

    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

    /// <summary>Launcher e negozi: non vanno mai disinstallati al posto di un gioco.</summary>
    private static readonly Regex Launchers = new(
        @"^(Steam|Epic Games Launcher|GOG GALAXY|Hydra|Hydra Launcher|Hydra Neo|Xbox|EA app|EA Desktop|Origin|Ubisoft Connect|Battle\.net|" +
        @"Rockstar Games Launcher|Amazon Games|itch|Playnite|Heroic.*|GameDock)$", RegexOptions.IgnoreCase);

    /// <summary>Voce di "App installate" la cui cartella contiene l'elemento (la più specifica).</summary>
    private static Registered? FindRegistered(string dir)
    {
        string full = Path.GetFullPath(dir).TrimEnd('\\') + "\\";
        Registered? best = null;
        foreach (var (hive, view) in Roots)
        {
            using var root = RegistryKey.OpenBaseKey(hive, view).OpenSubKey(UninstallKey);
            if (root == null) continue;
            foreach (var name in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(name);
                if (key == null || key.GetValue("SystemComponent") is int sc && sc == 1) continue;
                string display = key.GetValue("DisplayName") as string ?? "";
                string command = key.GetValue("UninstallString") as string ?? "";
                if (display.Length == 0 || command.Length == 0 || Launchers.IsMatch(display)) continue;

                string? folder = EntryFolder(key, command);
                if (folder == null || GameLocator.IsGenericFolder(folder)) continue;
                folder = folder.TrimEnd('\\') + "\\";
                if (!full.StartsWith(folder, StringComparison.OrdinalIgnoreCase)) continue;
                if (best == null || folder.Length > best.Folder.Length)
                    best = new Registered(display, command, $@"{hive}|{view}|{name}", folder);
            }
        }
        return best;
    }

    private static string? EntryFolder(RegistryKey key, string command)
    {
        try
        {
            if (key.GetValue("InstallLocation") is string loc && loc.Trim('"', ' ').Length > 0 && Path.IsPathRooted(loc.Trim('"', ' ')))
                return Path.GetFullPath(loc.Trim('"', ' '));
            if (key.GetValue("DisplayIcon") is string icon && SplitCommand(icon.Split(',')[0]).File is { } iconFile &&
                Path.IsPathRooted(iconFile) && !iconFile.Contains(@"\Installer\", StringComparison.OrdinalIgnoreCase))
                return Path.GetDirectoryName(iconFile);
            if (SplitCommand(command).File is { } exe && Path.IsPathRooted(exe) &&
                !exe.EndsWith("msiexec.exe", StringComparison.OrdinalIgnoreCase))
                return Path.GetDirectoryName(exe);
        }
        catch { }
        return null;
    }

    private static bool IsRegistered(string keyPath)
    {
        var parts = keyPath.Split('|');
        try
        {
            var hive = Enum.Parse<RegistryHive>(parts[0]);
            var view = Enum.Parse<RegistryView>(parts[1]);
            using var key = RegistryKey.OpenBaseKey(hive, view).OpenSubKey($@"{UninstallKey}\{parts[2]}");
            return key != null;
        }
        catch { return true; }
    }

    /// <summary>Programma di disinstallazione lasciato nella cartella del gioco (es. unins000.exe di Inno Setup).</summary>
    private static string? FindLocalUninstaller(string dir)
    {
        var d = new DirectoryInfo(dir);
        for (int level = 0; level < 3 && d != null && !GameLocator.IsGenericFolder(d.FullName); level++, d = d.Parent)
        {
            try
            {
                var exe = d.EnumerateFiles("*.exe")
                    .Where(f => Regex.IsMatch(f.Name, @"^(unins\d{3}|uninstall|uninst)\.exe$", RegexOptions.IgnoreCase))
                    .OrderBy(f => f.Name)
                    .FirstOrDefault();
                if (exe != null) return exe.FullName;
            }
            catch { }
        }
        return null;
    }

    // ------------------------------------------------------------------ utilità

    /// <summary>Controllo "il file non esiste più", valido solo se il file esiste ora (non .url/.lnk).</summary>
    private static Func<bool> PathGone(string path)
    {
        if (string.IsNullOrEmpty(path) || path.EndsWith(".url", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !(File.Exists(path) || Directory.Exists(path)))
            return () => false;
        return () => !File.Exists(path) && !Directory.Exists(path);
    }

    private static (string? File, string Args) SplitCommand(string command)
    {
        command = command.Trim();
        if (command.StartsWith('"'))
        {
            int end = command.IndexOf('"', 1);
            return end > 0 ? (command[1..end], command[(end + 1)..].Trim()) : (command.Trim('"'), "");
        }
        int exe = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? (command[..(exe + 4)], command[(exe + 4)..].Trim()) : (command, "");
    }

    private static void RunCommand(string command)
    {
        var (file, args) = SplitCommand(command);
        if (string.IsNullOrEmpty(file)) return;
        var info = new ProcessStartInfo(file, args) { UseShellExecute = true };
        if (Path.IsPathRooted(file) && Path.GetDirectoryName(file) is { } dir && Directory.Exists(dir)) info.WorkingDirectory = dir;
        Process.Start(info);
    }

    private static void Start(string target) => Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
}
