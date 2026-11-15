using System;
using System.Linq;
using System.Net.Http;

namespace GameDock;

/// <summary>Client HTTP unico per tutte le richieste di rete (icone, informazioni sui giochi, aggiornamenti).</summary>
internal static class Net
{
    public static readonly HttpClient Http = Create();

    private static HttpClient Create()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"GameDock/{App.VersionText} (https://github.com/fabioferrero90/GameDock)");
        return client;
    }
}

/// <summary>Lettura dei collegamenti .lnk (destinazione, argomenti, icona).</summary>
internal static class ShellLink
{
    public readonly record struct Info(string Target, string Arguments, string? IconLocation);

    public static Info? Read(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(path)) return null;
        try
        {
            var shell = Type.GetTypeFromProgID("WScript.Shell");
            if (shell == null) return null;
            dynamic ws = Activator.CreateInstance(shell)!;
            dynamic link = ws.CreateShortcut(path);
            string target = link.TargetPath, args = link.Arguments, icon = link.IconLocation;
            return new Info(target, args, icon == ",0" || icon.Length == 0 ? null : icon);
        }
        catch { return null; }
    }
}

internal static class Names
{
    /// <summary>Solo lettere e cifre minuscole: per confrontare nomi di giochi scritti in modi diversi.</summary>
    public static string Normalize(string s) =>
        new string(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
}
