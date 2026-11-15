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
}

/// <summary>
/// Disinstallazione dei giochi: Steam con il suo comando, Epic e Xbox aprendo la pagina del gioco, tutto il resto
/// (GOG, Hydra, programmi installati) con il programma di disinstallazione registrato in Windows.
/// </summary>
internal static class GameUninstaller
{
    public static UninstallPlan? Plan(DockItem item)
    {
        if (item.Kind != DockItemKind.App) return null;
        try
        {
            string text = LaunchText(item, out string? target);
            Func<bool> pathGone = PathGone(target ?? item.Path);

            if (Regex.Match(text, @"steam://(?:rungameid|run|launch)/(\d+)", RegexOptions.IgnoreCase) is { Success: true } steam)
                return SteamPlan(steam.Groups[1].Value, pathGone);

            if (item.Store == GameScanner.Epic &&
                Regex.Match(text, @"com\.epicgames\.launcher://apps/([^?\s""]+)", RegexOptions.IgnoreCase) is { Success: true } epic)
                return EpicPlan(Uri.UnescapeDataString(epic.Groups[1].Value).Split(':').Last(), pathGone);

            if (item.Store == GameScanner.Xbox &&
                Regex.Match(text, @"shell:AppsFolder\\([^!\s""]+)!", RegexOptions.IgnoreCase) is { Success: true } xbox)
                return XboxPlan(xbox.Groups[1].Value, pathGone);

            // Collegamento di Hydra: l'eseguibile del gioco è nel suo database
            if (target == null && HydraExe(text) is { } hydraExe)
            {
                target = hydraExe;
                pathGone = PathGone(hydraExe);
            }

            // Programmi e giochi installati in una cartella: si cerca il loro programma di disinstallazione
            string? file = target ?? item.Path;
            if (file.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".url", StringComparison.OrdinalIgnoreCase))
                return null;
            if (string.IsNullOrEmpty(file) || !(File.Exists(file) || Directory.Exists(file))) return null;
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
        }
        catch (Exception ex) { App.Log($"Disinstallazione: {ex.Message}"); }
        return null;
    }

    // ------------------------------------------------------------------ negozi

    private static UninstallPlan SteamPlan(string appId, Func<bool> pathGone) => new()
    {
        Description = Loc.Tr("Steam ti chiederà di confermare la disinstallazione.", "Steam will ask you to confirm the uninstall."),
        Start = () => Start($"steam://uninstall/{appId}"),
        IsGone = () => pathGone() || !GameScanner.SteamAppsFolders().Any(a => File.Exists(Path.Combine(a, $"appmanifest_{appId}.acf")))
    };

    private static UninstallPlan EpicPlan(string appName, Func<bool> pathGone) => new()
    {
        Description = Loc.Tr("Si aprirà la libreria di Epic Games: clicca \"⋯\" sul gioco e scegli Disinstalla.",
                             "The Epic Games library will open: click \"⋯\" on the game and choose Uninstall."),
        Start = () => Start("com.epicgames.launcher://library"),
        IsGone = () => pathGone() || !EpicInstalled(appName)
    };

    private static bool EpicInstalled(string appName)
    {
        if (!Directory.Exists(GameScanner.EpicManifests)) return false;
        foreach (var file in Directory.EnumerateFiles(GameScanner.EpicManifests, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (doc.RootElement.TryGetProperty("AppName", out var n) && n.GetString() == appName) return true;
            }
            catch { }
        }
        return false;
    }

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
        @"^(Steam|Epic Games Launcher|GOG GALAXY|Hydra|Hydra Launcher|Xbox|EA app|EA Desktop|Origin|Ubisoft Connect|Battle\.net|" +
        @"Rockstar Games Launcher|Amazon Games|itch|Playnite|Heroic.*|GameDock)$", RegexOptions.IgnoreCase);

    private static string? HydraExe(string text)
    {
        static (string, string)? Ids(string s) =>
            Regex.Match(s, @"hydralauncher://run\?(?=.*\bshop=([^&\s""]+))(?=.*\bobjectId=([^&\s""]+))", RegexOptions.IgnoreCase) is { Success: true } m
                ? (Uri.UnescapeDataString(m.Groups[1].Value), Uri.UnescapeDataString(m.Groups[2].Value))
                : null;

        if (Ids(text) is not { } wanted) return null;
        // Il database di Hydra viene letto al massimo una volta al minuto (il menu lo chiede a ogni apertura)
        if (_hydra == null || DateTime.Now - _hydraTime > TimeSpan.FromMinutes(1))
        {
            _hydra = GameScanner.ScanHydra().ToList();
            _hydraTime = DateTime.Now;
        }
        return _hydra.FirstOrDefault(g => g.Launch != null && Ids(g.Launch) == wanted)?.Exe;
    }

    private static List<FoundGame>? _hydra;
    private static DateTime _hydraTime;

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
                if (folder == null || IsGenericFolder(folder)) continue;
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

    /// <summary>Cartelle che contengono molti programmi: non identificano un'installazione.</summary>
    private static bool IsGenericFolder(string folder)
    {
        string f = Path.GetFullPath(folder).TrimEnd('\\');
        if (Path.GetPathRoot(f)?.TrimEnd('\\').Equals(f, StringComparison.OrdinalIgnoreCase) == true) return true;
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var generic = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.System),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            local, Path.Combine(local, "Programs"), Path.Combine(local, "Temp")
        };
        if (generic.Any(g => g.Length > 0 && g.TrimEnd('\\').Equals(f, StringComparison.OrdinalIgnoreCase))) return true;
        // Cartelle-libreria come D:\Games o steamapps\common
        string name = Path.GetFileName(f).ToLowerInvariant();
        return name is "games" or "common" or "steamapps" or "xboxgames" or "epic games" or "gog games" or "programs";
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
        for (int level = 0; level < 3 && d != null && !IsGenericFolder(d.FullName); level++, d = d.Parent)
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
