using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace GameDock;

/// <summary>Novità della versione installata, mostrate una volta dopo un aggiornamento (e dal menu).</summary>
internal sealed class WhatsNewDialog : Window
{
    public WhatsNewDialog()
    {
        UiKit.SetupDialog(this, Loc.Tr("Novità di GameDock", "What's new in GameDock"), showInTaskbar: true);

        var logo = new Image { Source = App.AppIconLarge, Width = 56, Height = 56, Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Top };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);

        var heading = new StackPanel();
        heading.Children.Add(new TextBlock
        {
            Text = Loc.Tr($"Novità di GameDock {Updater.Current}", $"What's new in GameDock {Updater.Current}"),
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        });
        heading.Children.Add(new TextBlock
        {
            Text = Loc.Tr("GameDock è stato aggiornato. Ecco cosa è cambiato.", "GameDock has been updated. Here's what changed."),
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
                Text = UpdateDialog.CleanNotes(Notes(Updater.Current) ?? Loc.Tr("Nessuna nota per questa versione.", "No notes for this version.")),
                FontSize = 13,
                LineHeight = 19,
                Foreground = UiKit.Brush("#D9FFFFFF"),
                TextWrapping = TextWrapping.Wrap
            },
            MaxHeight = 380,
            Width = 520,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(12, 10, 12, 10),
            Background = UiKit.Brush(UiKit.Card),
            Margin = new Thickness(0, 16, 0, 0)
        };

        var ok = new Button
        {
            Content = Loc.Tr("Continua", "Continue"),
            Style = UiKit.ButtonStyle(UiKit.Accent),
            IsDefault = true,
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        ok.Click += (_, _) => DialogResult = true;

        var panel = new StackPanel();
        panel.Children.Add(top);
        panel.Children.Add(notes);
        panel.Children.Add(ok);
        Content = UiKit.Frame(this, panel, padding: 20);
    }

    /// <summary>Sezione "## x.y.z" del registro delle modifiche incluso nell'app, nella lingua dell'interfaccia.</summary>
    public static string? Notes(Version version)
    {
        string resource = Loc.Language == Loc.Italian ? "Changelog.it.md" : "Changelog.en.md";
        try
        {
            using var stream = typeof(WhatsNewDialog).Assembly.GetManifestResourceStream(resource);
            if (stream == null) return null;
            string text = new StreamReader(stream).ReadToEnd().Replace("\r\n", "\n");
            var m = Regex.Match(text, $@"^## {Regex.Escape(version.ToString())}\b.*?\n(.*?)(?=^## |\z)", RegexOptions.Multiline | RegexOptions.Singleline);
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }
        catch { return null; }
    }
}
