using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GameDock;

internal sealed class SteamArtwork(string directory)
{
    private readonly Dictionary<SteamEntry, GameInfo?> previews = new();
    private readonly List<string> created = new();
    public int Icons { get; private set; }
    public int Covers { get; private set; }

    public async Task Prepare(List<SteamEntry> games, Action<string> progress)
    {
        int count = 0;
        foreach (var group in games.Chunk(4))
        {
            progress(Loc.Tr($"Immagini {count + 1}–{count + group.Length} di {games.Count}",
                $"Artwork {count + 1}–{count + group.Length} of {games.Count}"));
            await Task.WhenAll(group.Select(async game =>
            {
                if (game.Item == null) return;
                try { previews[game] = await GameInfoService.GetAsync(game.Item).WaitAsync(TimeSpan.FromSeconds(15)); }
                catch (Exception ex) { App.Log($"Steam: {game.Name}: {ex.Message}"); }
            }));
            count += group.Length;
            await Task.Yield();
        }
    }

    private string? Write(string key, Func<BitmapSource?> load)
    {
        try
        {
            string stem = Path.Combine(directory, key);
            foreach (string ext in new[] { ".png", ".jpg", ".jpeg", ".webp", ".ico" })
                if (File.Exists(stem + ext)) return stem + ext;
            if (load() is not BitmapSource image) return null;
            Directory.CreateDirectory(directory);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            string path = stem + ".png";
            using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            created.Add(path);
            try { encoder.Save(stream); }
            catch { stream.Dispose(); File.Delete(path); throw; }
            return path;
        }
        catch (Exception ex) { App.Log($"Steam: {key}: {ex.Message}"); return null; }
    }

    private static BitmapSource? Load(string? path)
    {
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        return BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }

    public string Export(SteamEntry game, uint id)
    {
        if (game.Item is not { } item) return "";
        var info = previews.GetValueOrDefault(game);
        string? icon = Write($"{id}_icon", () => IconHelper.GetIcon(item.IconSource) as BitmapSource);
        if (icon != null) Icons++;
        if (Write($"{id}p", () =>
        {
            var custom = LoadIconCover(item.CustomCover) ?? LoadIconCover(item.Icon);
            return custom ?? Load(info?.CoverPath);
        }) != null) Covers++;
        if (info?.HeroPath != null)
        {
            var hero = Write($"{id}_hero", () => Load(info.HeroPath));
            if (hero != null) Write($"{id}", () => Load(hero));
        }
        return icon ?? "";
    }

    private static BitmapSource? LoadIconCover(string? path)
    {
        if (Path.GetExtension(path)?.ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".bmp")) return null;
        try
        {
            var image = Load(path);
            return image != null && image.PixelHeight > image.PixelWidth ? image : null;
        }
        catch (Exception) { return null; }
    }

    public void Rollback()
    {
        foreach (string file in created)
            try { File.Delete(file); } catch (Exception ex) { App.Log(ex.Message); }
    }
}

internal static class SteamClient
{
    private static bool Running()
    {
        var processes = Process.GetProcessesByName("steam");
        foreach (var p in processes) p.Dispose();
        return processes.Length > 0;
    }

    private static void Start(string exe, string args) =>
        Process.Start(new ProcessStartInfo(exe, args) { WorkingDirectory = Path.GetDirectoryName(exe)! })?.Dispose();

    public static async Task<string?> Stop(Window owner, string exe)
    {
        if (!Running()) return null;
        Start(exe, "-shutdown");
        for (int i = 0; i < 80; i++)
        {
            await Task.Delay(250);
            if (!Running()) return exe;
        }
        if (MessageBox.Show(owner, Loc.Tr(
            "Steam è ancora aperto. Forzare la chiusura? Potresti interrompere una partita o la sincronizzazione cloud.",
            "Steam is still open. Force quit? This may interrupt a game or cloud sync."),
            "GameDock", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            throw new OperationCanceledException();
        foreach (var p in Process.GetProcessesByName("steam"))
        {
            using (p)
            {
                try
                {
                    if (!string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) continue;
                    p.Kill();
                    await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                }
                catch (InvalidOperationException) when (p.HasExited) { }
            }
        }
        if (Running()) throw new IOException(Loc.Tr("Steam è ancora aperto.", "Steam is still running."));
        return exe;
    }

    public static void Restart(string exe)
    {
        if (!Running()) Start(exe, "");
    }
}
