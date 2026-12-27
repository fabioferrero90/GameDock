using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace GameDock;

internal sealed class ImproveGameDialog : Window
{
    private sealed record Match(string Name, string Id)
    {
        public override string ToString() => $"{Name}  ·  {Id}";
    }

    public ImproveGameDialog(DockItem item)
    {
        Title = Loc.Tr("Migliora gioco", "Improve game") + " — " + item.Name;
        Icon = App.AppIcon;
        Width = 500;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = UiKit.Brush("#FF202025");
        Foreground = Brushes.White;
        var panel = new StackPanel { Margin = new Thickness(22) };
        Content = panel;
        panel.Children.Add(new TextBlock { Text = Loc.Tr("Titolo o AppID Steam", "Title or Steam AppID"), FontSize = 16 });
        var bar = new DockPanel { Margin = new Thickness(0, 10, 0, 12) };
        panel.Children.Add(bar);
        var find = new Button { Content = Loc.Tr("Cerca", "Search"), IsDefault = true, Padding = new Thickness(16, 5, 16, 5) };
        DockPanel.SetDock(find, Dock.Right);
        bar.Children.Add(find);
        var query = new TextBox { Text = item.Name, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 0, 8, 0) };
        bar.Children.Add(query);
        var matches = new ComboBox { Padding = new Thickness(7) };
        panel.Children.Add(matches);
        var previews = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        panel.Children.Add(previews);
        (Image, CheckBox) Preview(string label, double size)
        {
            var column = new StackPanel { Width = 205, Margin = new Thickness(0, 16, 0, 12) };
            previews.Children.Add(column);
            var image = new Image { Width = size, Height = 216, Stretch = Stretch.Uniform };
            column.Children.Add(image);
            var check = new CheckBox { Content = label, Foreground = Brushes.White, IsEnabled = false,
                Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            column.Children.Add(check);
            return (image, check);
        }
        var (cover, useCover) = Preview(Loc.Tr("Copertina", "Cover"), 144);
        var (icon, useIcon) = Preview(Loc.Tr("Icona", "Icon"), 96);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 38, Foreground = Brushes.LightGray };
        panel.Children.Add(status);
        var apply = new Button { Content = Loc.Tr("Applica selezione", "Apply selection"), Padding = new Thickness(12, 8, 12, 8), IsEnabled = false };
        panel.Children.Add(apply);
        string? poster = null, badge = null;
        int selection = 0, search = 0;
        void Enable() => apply.IsEnabled = useCover.IsChecked == true || useIcon.IsChecked == true;
        useCover.Click += (_, _) => Enable();
        useIcon.Click += (_, _) => Enable();
        matches.SelectionChanged += async (_, _) =>
        {
            int version = ++selection;
            cover.Source = icon.Source = null;
            useCover.IsChecked = useIcon.IsChecked = false;
            apply.IsEnabled = useCover.IsEnabled = useIcon.IsEnabled = false;
            if (matches.SelectedItem is not Match match) return;
            status.Text = Loc.Tr("Caricamento anteprime…", "Loading previews…");
            try
            {
                var art = GameInfoService.SteamCoverAsync(match.Id);
                var client = OnlineIcons.DownloadClientIconAsync(match.Id, 0);
                await Task.WhenAll(art, client);
                if (version != selection || !IsVisible) return;
                poster = await art;
                badge = await client;
                if (poster != null) cover.Source = IconHelper.GetIcon(poster);
                if (badge != null) icon.Source = IconHelper.GetIcon(badge);
                useCover.IsChecked = useCover.IsEnabled = cover.Source != null;
                useIcon.IsChecked = useIcon.IsEnabled = icon.Source != null;
                Enable();
                status.Text = !apply.IsEnabled ? Loc.Tr("Nessuna immagine disponibile. Prova un’altra edizione.", "No artwork available. Try another edition.")
                    : !useIcon.IsEnabled ? Loc.Tr("Icona non disponibile. Resterà quella attuale.", "Icon unavailable. Your current icon will remain.")
                    : !useCover.IsEnabled ? Loc.Tr("Copertina non disponibile. Resterà quella attuale.", "Cover unavailable. Your current cover will remain.")
                    : Loc.Tr("Scegli quali immagini sostituire.", "Choose which images to replace.");
            }
            catch (Exception ex) { if (version == selection) status.Text = ex.Message; }
        };
        async Task Search()
        {
            int version = ++search;
            matches.Items.Clear();
            string term = query.Text.Trim();
            status.Text = Loc.Tr("Ricerca su Steam…", "Searching Steam…");
            try
            {
                if (uint.TryParse(term, out uint id) && id > 0) matches.Items.Add(new Match("Steam", id.ToString()));
                if (term.Length > 0 && matches.Items.Count == 0)
                {
                    string url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(term)}&cc={Loc.SteamCountry}&l={Loc.SteamLanguage}";
                    using var doc = JsonDocument.Parse(await Net.Http.GetStringAsync(url));
                    if (version != search || !IsVisible) return;
                    foreach (var entry in doc.RootElement.GetProperty("items").EnumerateArray())
                        if (uint.TryParse(entry.GetProperty("id").ToString(), out uint appId))
                            matches.Items.Add(new Match(entry.GetProperty("name").GetString() ?? term, appId.ToString()));
                }
                if (matches.Items.Count > 0) matches.SelectedIndex = 0;
                else status.Text = Loc.Tr("Nessun risultato. Prova un altro titolo o l’AppID.", "No results. Try another title or AppID.");
            }
            catch (Exception ex) { if (version == search) status.Text = ex.Message; }
        }
        find.Click += async (_, _) => await Search();
        Loaded += async (_, _) => { query.Focus(); query.SelectAll(); await Search(); };
        apply.Click += (_, _) =>
        {
            try
            {
                if (useCover.IsChecked == true && poster != null)
                {
                    string folder = Path.Combine(ConfigStore.Folder, "Icons");
                    Directory.CreateDirectory(folder);
                    string target = Path.Combine(folder, Path.GetFileName(poster));
                    File.Copy(poster, target, true);
                    item.CustomCover = target;
                }
                if (useIcon.IsChecked == true) item.Icon = badge;
                DialogResult = true;
            }
            catch (Exception ex) { status.Text = ex.Message; }
        };
    }
}
