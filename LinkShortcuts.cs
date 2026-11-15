using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;

namespace GameDock;

/// <summary>Trasforma un link trascinato (es. da un browser) in un collegamento .url salvato da GameDock.</summary>
internal static class LinkShortcuts
{
    private static readonly string Folder = Path.Combine(ConfigStore.Folder, "Links");

    public static bool HasLink(IDataObject data) => TryGetUrl(data) != null;

    public static string? TryGetUrl(IDataObject data)
    {
        foreach (var format in new[] { "UniformResourceLocatorW", "UniformResourceLocator", DataFormats.UnicodeText, DataFormats.Text })
        {
            string? text = ReadString(data, format);
            if (string.IsNullOrWhiteSpace(text)) continue;
            text = text.Split('\r', '\n', '\0')[0].Trim();
            if (Uri.TryCreate(text, UriKind.Absolute, out var uri) && !uri.IsFile && !string.IsNullOrEmpty(uri.Scheme))
                return uri.AbsoluteUri;
        }
        return null;
    }

    /// <summary>Crea il file .url e ne restituisce il percorso.</summary>
    public static string CreateShortcut(IDataObject data, string url)
    {
        string title = TryGetTitle(data) ?? (Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : "Link");
        if (title.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) title = title[..^4];

        var invalid = Path.GetInvalidFileNameChars();
        title = new string(title.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (title.Length == 0) title = "Link";
        if (title.Length > 80) title = title[..80];

        Directory.CreateDirectory(Folder);
        string path = Path.Combine(Folder, title + ".url");
        for (int i = 2; File.Exists(path); i++)
            path = Path.Combine(Folder, $"{title} ({i}).url");

        File.WriteAllText(path, $"[InternetShortcut]\r\nURL={url}\r\n", Encoding.UTF8);
        return path;
    }

    /// <summary>I browser forniscono il titolo della pagina come nome del file virtuale "Titolo.url".</summary>
    private static string? TryGetTitle(IDataObject data)
    {
        try
        {
            if (data.GetData("FileGroupDescriptorW") is MemoryStream ms)
            {
                var bytes = ms.ToArray();
                const int nameOffset = 4 + 72; // cItems + campi di FILEDESCRIPTORW prima di cFileName
                if (bytes.Length >= nameOffset + 2)
                {
                    string name = Encoding.Unicode.GetString(bytes, nameOffset, Math.Min(520, bytes.Length - nameOffset));
                    name = name.Split('\0')[0].Trim();
                    if (name.Length > 0) return name;
                }
            }
        }
        catch { }
        return null;
    }

    private static string? ReadString(IDataObject data, string format)
    {
        try
        {
            if (!data.GetDataPresent(format)) return null;
            object? value = data.GetData(format);
            if (value is string s) return s;
            if (value is MemoryStream ms)
            {
                var bytes = ms.ToArray();
                return format.EndsWith("W") ? Encoding.Unicode.GetString(bytes) : Encoding.Default.GetString(bytes);
            }
        }
        catch { }
        return null;
    }
}
