using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GameDock;

/// <summary>Avviso di nuova versione con le novità; scarica, verifica e installa l'aggiornamento.</summary>
internal sealed class UpdateDialog : Window
{
    private readonly UpdateInfo _update;
    private readonly TextBlock _status;
    private readonly Button _install, _later, _skip;

    /// <summary>true se l'utente ha scelto di saltare questa versione.</summary>
    public bool SkipVersion { get; private set; }

    public UpdateDialog(UpdateInfo update)
    {
        _update = update;
        UiKit.SetupDialog(this, Loc.Tr("Aggiornamento di GameDock", "GameDock update"), showInTaskbar: true);

        var logo = new Image { Source = App.AppIconLarge, Width = 56, Height = 56, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);

        var heading = new StackPanel();
        heading.Children.Add(new TextBlock
        {
            Text = Loc.Tr($"GameDock {update.Version} è disponibile", $"GameDock {update.Version} is available"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        });
        heading.Children.Add(new TextBlock
        {
            Text = Loc.Tr($"Stai usando la versione {Updater.Current}.", $"You're using version {Updater.Current}."),
            FontSize = 12.5,
            Foreground = UiKit.Brush("#99FFFFFF"),
            Margin = new Thickness(0, 3, 0, 0)
        });

        var top = new DockPanel();
        DockPanel.SetDock(logo, Dock.Left);
        top.Children.Add(logo);
        top.Children.Add(heading);

        var notes = new ScrollViewer
        {
            Content = new TextBlock
            {
                Text = CleanNotes(update.Notes),
                FontSize = 13,
                LineHeight = 19,
                Foreground = UiKit.Brush("#D9FFFFFF"),
                TextWrapping = TextWrapping.Wrap
            },
            MaxHeight = 260,
            Width = 460,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 10, 12, 10),
            Background = UiKit.Brush(UiKit.Card),
            Margin = new Thickness(0, 16, 0, 0)
        };

        _status = new TextBlock
        {
            FontSize = 12.5,
            Foreground = UiKit.Brush("#B3FFFFFF"),
            Margin = new Thickness(0, 12, 0, 0),
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 460,
            Visibility = Visibility.Collapsed
        };

        _skip = new Button { Content = Loc.Tr("Salta questa versione", "Skip this version"), Style = UiKit.ButtonStyle(UiKit.Neutral), Margin = new Thickness(0, 0, 8, 0) };
        _later = new Button { Content = Loc.Tr("Più tardi", "Later"), Style = UiKit.ButtonStyle(UiKit.Neutral), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        _install = new Button
        {
            Content = Updater.IsInstalled ? Loc.Tr("Aggiorna ora", "Update now") : Loc.Tr("Apri la pagina di download", "Open download page"),
            Style = UiKit.ButtonStyle(UiKit.Accent),
            IsDefault = true
        };
        _skip.Click += (_, _) => { SkipVersion = true; DialogResult = false; };
        _install.Click += async (_, _) => await InstallAsync();

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(_skip);
        buttons.Children.Add(_later);
        buttons.Children.Add(_install);

        var panel = new StackPanel();
        panel.Children.Add(top);
        panel.Children.Add(notes);
        panel.Children.Add(_status);
        panel.Children.Add(buttons);
        Content = UiKit.Frame(this, panel, padding: 20);

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && _install.IsEnabled) { DialogResult = false; e.Handled = true; }
        };
    }

    private async System.Threading.Tasks.Task InstallAsync()
    {
        // Versione portatile: niente installer da eseguire, si apre la pagina della release
        if (!Updater.IsInstalled)
        {
            Updater.OpenReleasePage(_update.PageUrl);
            DialogResult = false;
            return;
        }

        _install.IsEnabled = _later.IsEnabled = _skip.IsEnabled = false;
        _status.Visibility = Visibility.Visible;
        _status.Text = Loc.Tr("Download dell'aggiornamento…", "Downloading the update…");
        try
        {
            var progress = new Progress<double>(p =>
                _status.Text = Loc.Tr($"Download dell'aggiornamento… {p:P0}", $"Downloading the update… {p:P0}"));
            string setup = await Updater.DownloadAsync(_update, progress);
            _status.Text = Loc.Tr("Installazione: GameDock si chiuderà e si riaprirà da solo.", "Installing: GameDock will close and reopen by itself.");
            Updater.RunInstaller(setup);
        }
        catch (Exception ex)
        {
            App.Log($"Aggiornamento non riuscito: {ex.Message}");
            _status.Text = Loc.Tr($"Aggiornamento non riuscito: {ex.Message}", $"Update failed: {ex.Message}");
            _install.IsEnabled = _later.IsEnabled = _skip.IsEnabled = true;
        }
    }

    /// <summary>Note di rilascio in Markdown → testo semplice.</summary>
    internal static string CleanNotes(string markdown)
    {
        string text = Regex.Replace(markdown, @"^#+\s*", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"\*\*|__|`", "");
        text = Regex.Replace(text, @"(?<![\w*])\*([^*\n]+)\*(?![\w*])", "$1"); // corsivo
        text = Regex.Replace(text, @"^\s*[-*]\s+", "•  ", RegexOptions.Multiline);
        text = Regex.Replace(text, @"\[([^\]]+)\]\([^)]+\)", "$1");
        text = Regex.Replace(text, @"^-{3,}\s*$", "", RegexOptions.Multiline);
        text = Regex.Replace(text, @"\n{3,}", "\n\n");
        return text.Trim();
    }
}
