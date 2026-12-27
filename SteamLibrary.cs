using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;

namespace GameDock;

internal record SteamEntry(string Name, string Exe, string Args, string? Original = null, string? Target = null)
{
    public DockItem? Item { get; init; }
    public static SteamEntry? From(DockItem item)
    {
        if (item.Kind != DockItemKind.App || item.IsFolder || item.Store == GameScanner.Steam) return null;
        var info = GameLocator.Locate(item);
        var launch = item.Launch ?? GameLocator.StoreLaunch(item);
        if (info.SteamAppId != null || launch?.StartsWith("steam:", StringComparison.OrdinalIgnoreCase) == true ||
            info.Text.Contains("steam://", StringComparison.OrdinalIgnoreCase)) return null;

        string exe = item.Path, args = "";
        if (!string.IsNullOrEmpty(launch))
        {
            if (launch.Contains('"') || launch.Contains('\0')) return null;
            exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            args = $"\"{launch}\"";
        }
        else if (!File.Exists(exe)) return null;
        else if (!exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            if (!exe.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) &&
                !exe.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) return null;
            args = $"\"{exe}\"";
            exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        }
        return new(item.Name, exe, args, item.OriginalName, info.Target) { Item = item };
    }
}

// Read only the fields needed for matching. Preserve existing records byte for byte.
internal sealed class SteamLibrary
{
    private readonly string path;
    private readonly byte[] data;
    private readonly int end;
    private int next;
    private readonly HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> commands = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<uint> ids = new();
    private static string Clean(string value) => value.Trim().Trim('"').Replace('/', '\\');
    private static string Key(string exe, string args) => Clean(exe) + "\0" + Clean(args);

    public SteamLibrary(string file)
    {
        path = file;
        data = File.Exists(file) ? File.ReadAllBytes(file) : "\0shortcuts\0\x08\x08"u8.ToArray();
        using var r = new BinaryReader(new MemoryStream(data));
        string ReadText()
        {
            int start = (int)r.BaseStream.Position;
            while (r.ReadByte() != 0) { }
            return Encoding.UTF8.GetString(data, start, (int)r.BaseStream.Position - start - 1);
        }
        void Fields(int depth, Dictionary<string,string> entry)
        {
            if (depth > 16) throw new InvalidDataException();
            int type;
            while ((type = r.ReadByte()) != 8)
            {
                string key = ReadText();
                switch (type)
                {
                    case 0: Fields(depth + 1, entry); break;
                    case 1:
                        string value = ReadText();
                        if (depth == 0) entry[key] = value;
                        break;
                    case 2:
                        uint number = r.ReadUInt32();
                        if (depth == 0 && key.Equals("appid", StringComparison.OrdinalIgnoreCase)) ids.Add(number);
                        break;
                    case 7: r.ReadUInt64(); break;
                    default: throw new InvalidDataException("shortcuts.vdf");
                }
            }
        }
        if (r.ReadByte() != 0 || ReadText() != "shortcuts") throw new InvalidDataException("shortcuts.vdf");
        int kind;
        while ((kind = r.ReadByte()) != 8)
        {
            if (kind != 0 || !int.TryParse(ReadText(), out int index) || index < 0) throw new InvalidDataException();
            next = Math.Max(next, checked(index + 1));
            var fields = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            Fields(0, fields);
            names.Add(fields.GetValueOrDefault("AppName", "").Trim());
            commands.Add(Key(fields.GetValueOrDefault("Exe", ""), fields.GetValueOrDefault("LaunchOptions", "")));
        }
        end = (int)r.BaseStream.Position - 1;
        if (data.Skip(end).Any(b => b != 8)) throw new InvalidDataException("shortcuts.vdf");
    }

    public IEnumerable<SteamEntry> Missing(IEnumerable<SteamEntry> games)
    {
        var seenNames = new HashSet<string>(names, names.Comparer);
        var seenCommands = new HashSet<string>(commands, commands.Comparer);
        foreach (var g in games)
        {
            if (string.IsNullOrWhiteSpace(g.Name) || seenNames.Contains(g.Name.Trim()) ||
                (g.Original != null && seenNames.Contains(g.Original.Trim())) ||
                (g.Target != null && seenCommands.Contains(Key(g.Target, ""))) ||
                !seenCommands.Add(Key(g.Exe, g.Args))) continue;
            seenNames.Add(g.Name.Trim());
            if (g.Target != null) seenCommands.Add(Key(g.Target, ""));
            yield return g;
        }
    }

    public byte[] Append(IEnumerable<SteamEntry> games, Func<SteamEntry, uint, string>? artwork = null)
    {
        using var buffer = new MemoryStream();
        using var w = new BinaryWriter(buffer);
        void Text(string s)
        {
            if (s.Contains('\0')) throw new InvalidDataException();
            w.Write(Encoding.UTF8.GetBytes(s));
            w.Write((byte)0);
        }
        void StringField(string key, string value) { w.Write((byte)1); Text(key); Text(value); }
        void Number(string key, uint value) { w.Write((byte)2); Text(key); w.Write(value); }
        w.Write(data, 0, end);
        int index = next;
        var used = new HashSet<uint>(ids);
        foreach (var g in Missing(games))
        {
            string exe = $"\"{g.Exe}\"";
            uint crc = uint.MaxValue;
            foreach (byte b in Encoding.UTF8.GetBytes(exe + g.Name))
            {
                crc ^= b;
                for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ ((crc & 1) == 1 ? 0xedb88320u : 0u);
            }
            uint id = ~crc | 0x80000000u;
            while (!used.Add(id)) id = (id + 1) | 0x80000000u;
            w.Write((byte)0); Text(index++.ToString());
            Number("appid", id);
            StringField("AppName", g.Name);
            StringField("Exe", exe);
            StringField("StartDir", $"\"{Path.GetDirectoryName(g.Exe)}\"");
            StringField("icon", artwork?.Invoke(g, id) ?? "");
            StringField("ShortcutPath", "");
            StringField("LaunchOptions", g.Args);
            Number("IsHidden", 0);
            Number("AllowDesktopConfig", 1);
            Number("AllowOverlay", 1);
            Number("OpenVR", 0);
            Number("Devkit", 0);
            StringField("DevkitGameID", "");
            Number("LastPlayTime", 0);
            w.Write((byte)0); Text("tags");
            w.Write((byte)8); w.Write((byte)8);
        }
        w.Write(data, end, data.Length - end);
        return buffer.ToArray();
    }

    public string? Save(IEnumerable<SteamEntry> games, Func<SteamEntry, uint, string>? artwork = null)
    {
        byte[] result = Append(games, artwork);
        if (result.SequenceEqual(data)) return null;
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllBytes(temp, result);
            _ = new SteamLibrary(temp);
            if (Process.GetProcessesByName("steam").Length > 0)
                throw new IOException(Loc.Tr("Esci completamente da Steam e riprova.", "Exit Steam completely and retry."));
            if (!File.Exists(path))
            {
                if (end != 11) throw new IOException("shortcuts.vdf");
                File.Move(temp, path);
                return null;
            }
            if (!File.ReadAllBytes(path).SequenceEqual(data))
                throw new IOException(Loc.Tr("Libreria cambiata. Riapri la finestra.", "Library changed. Reopen this window."));
            string backup = path + "." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".bak";
            File.Replace(temp, path, backup);
            return backup;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
