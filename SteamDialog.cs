using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace GameDock;

internal sealed class SteamDialog : Window
{
    private sealed record Profile(string Id, string? Nickname)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Nickname) ? Id : $"{Nickname} ({Id})";
    }

    private static Dictionary<uint, string> ReadNicknames(string root)
    {
        var names = new Dictionary<uint, string>();
        try
        {
            uint? current = null;
            foreach (string line in File.ReadLines(Path.Combine(root, "config", "loginusers.vdf")))
            {
                string text = line.Trim();
                if (text == "}") current = null;
                else if (ulong.TryParse(text.Trim('"'), out ulong steamId))
                    current = unchecked((uint)steamId); // SteamID64 stores the account ID in its low 32 bits.
                else if (current is uint id && text.StartsWith("\"PersonaName\"", StringComparison.OrdinalIgnoreCase))
                {
                    string value = text["\"PersonaName\"".Length..].Trim();
                    if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
                        names[id] = value[1..^1].Replace("\\\"", "\"").Replace("\\\\", "\\");
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Profile directories remain usable even when Steam's nickname cache is unavailable.
        }
        return names;
    }

    public SteamDialog(IEnumerable<DockItem> items)
    {
        Title = Loc.Tr("Aggiungi giochi a Steam", "Add games to Steam");
        Width = 540; Height = 560; MinWidth = 390; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = App.AppIcon;
        var panel = new DockPanel { Margin = new Thickness(18) };
        Content = panel;
        void Place(FrameworkElement element, Dock side = Dock.Top)
        {
            element.Margin = new Thickness(0, 4, 0, 6);
            DockPanel.SetDock(element, side);
            panel.Children.Add(element);
        }
        Place(new TextBlock { Text = Loc.Tr("Profilo Steam (nickname e ID)", "Steam profile (nickname and ID)") });
        var profiles = new ComboBox { Padding = new Thickness(6) };
        Place(profiles);
        Place(new TextBlock { TextWrapping = TextWrapping.Wrap, Text = Loc.Tr(
            "Importa anche icone e copertine disponibili. Steam verrà chiuso e riaperto automaticamente. Termina prima le partite e le sincronizzazioni.",
            "Includes available icons and covers. Steam will close and restart automatically. Finish games and cloud sync first.") });
        var all = new CheckBox { Content = Loc.Tr("Seleziona tutti", "Select all"), IsEnabled = false };
        Place(all);
        var add = new Button { IsEnabled = false, Padding = new Thickness(12, 7, 12, 7), Content = Title };
        Place(add, Dock.Bottom);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        Place(status, Dock.Bottom);
        var list = new ListBox();
        Place(list);
        var games = items.Select(SteamEntry.From).OfType<SteamEntry>().OrderBy(g => g.Name).ToList();
        string file = "", exe = "";
        var rows = new List<CheckBox>();
        void Update()
        {
            int count = rows.Count(c => c.IsChecked == true);
            add.IsEnabled = count > 0;
            all.IsEnabled = rows.Count > 0;
            all.IsChecked = count == rows.Count && count > 0;
            status.Text = rows.Count == 0 ? Loc.Tr("Nessun nuovo collegamento disponibile.", "No new shortcuts available.")
                : Loc.Tr($"Selezionati {count} di {rows.Count}", $"Selected {count} of {rows.Count}");
        }
        all.Click += (_, _) =>
        {
            foreach (var row in rows) row.IsChecked = all.IsChecked;
            Update();
        };
        try
        {
            string? root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            string users = Path.Combine(root ?? "", "userdata");
            if (root == null || !Directory.Exists(users)) throw new DirectoryNotFoundException("Steam userdata");
            exe = Path.GetFullPath(Path.Combine(root, "steam.exe"));
            var nicknames = ReadNicknames(root);
            foreach (var dir in Directory.GetDirectories(users))
                if (uint.TryParse(Path.GetFileName(dir), out uint id) && id > 0 && Directory.Exists(Path.Combine(dir, "config")))
                    profiles.Items.Add(new Profile(Path.GetFileName(dir), nicknames.GetValueOrDefault(id)));
            profiles.SelectionChanged += (_, _) =>
            {
                rows.Clear(); list.Items.Clear(); Update();
                try
                {
                    file = Path.Combine(users, ((Profile)profiles.SelectedItem).Id, "config", "shortcuts.vdf");
                    var library = new SteamLibrary(file);
                    foreach (var game in library.Missing(games))
                    {
                        var row = new CheckBox { Content = new TextBlock { Text = game.Name }, Tag = game,
                            IsChecked = true, ToolTip = game.Args.Length > 0 ? game.Args : game.Exe, Margin = new Thickness(4) };
                        row.Click += (_, _) => Update();
                        rows.Add(row);
                        list.Items.Add(row);
                    }
                    Update();
                }
                catch (Exception ex) { status.Text = "shortcuts.vdf — " + ex.Message; }
            };
            if (profiles.Items.Count == 1) profiles.SelectedIndex = 0;
            else status.Text = profiles.Items.Count == 0 ? Loc.Tr("Accedi a Steam almeno una volta.", "Sign into Steam first.")
                : Loc.Tr("Scegli il profilo di destinazione.", "Choose a destination profile.");
        }
        catch (Exception ex) { status.Text = ex.Message; }

        bool busy = false;
        Closing += (_, e) => { if (busy) e.Cancel = true; };
        add.Click += async (_, _) =>
        {
            var selected = rows.Where(c => c.IsChecked == true).Select(c => (SteamEntry)c.Tag).ToList();
            var images = new SteamArtwork(Path.Combine(Path.GetDirectoryName(file)!, "grid"));
            string? restart = null, result = null;
            busy = true;
            profiles.IsEnabled = list.IsEnabled = add.IsEnabled = all.IsEnabled = false;
            try
            {
                if (!File.Exists(exe)) throw new FileNotFoundException(exe);
                await images.Prepare(selected, text => status.Text = text);
                status.Text = Loc.Tr("Chiusura di Steam…", "Closing Steam…");
                restart = await SteamClient.Stop(this, exe);
                // Steam can rewrite shortcuts.vdf during shutdown.
                var library = new SteamLibrary(file);
                var games = library.Missing(selected).ToList();
                status.Text = Loc.Tr("Salvataggio…", "Saving…");
                await System.Threading.Tasks.Task.Yield();
                string? backup;
                try { backup = library.Save(games, images.Export); }
                catch { images.Rollback(); throw; }
                restart = exe;
                result = Loc.Tr($"Aggiunti {games.Count} giochi, {images.Icons} icone e {images.Covers} copertine.",
                    $"Added {games.Count} games, {images.Icons} icons and {images.Covers} covers.")
                    + (backup == null ? "" : "\n\nBackup: " + backup);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { result = ex.Message; }
            finally
            {
                if (restart != null)
                {
                    try { SteamClient.Restart(restart); }
                    catch (Exception ex) { result += "\n" + Loc.Tr("Riapri Steam manualmente. ", "Reopen Steam manually. ") + ex.Message; }
                }
                busy = false;
                profiles.IsEnabled = list.IsEnabled = true;
                Update();
            }
            if (result != null)
            {
                MessageBox.Show(this, result, Title);
                Close();
            }
        };
    }
}
