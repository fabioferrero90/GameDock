using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace GameDock;

/// <summary>Piccola finestra scura per rinominare un elemento della dock.</summary>
internal sealed class RenameDialog : Window
{
    private readonly TextBox _box;

    public string Value => _box.Text.Trim();

    public RenameDialog(string current, string original)
    {
        UiKit.SetupDialog(this, Loc.Tr("Rinomina", "Rename"));

        var title = new TextBlock
        {
            Text = Loc.Tr("Rinomina", "Rename"),
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 10)
        };

        _box = new TextBox
        {
            Text = current,
            Width = 320,
            FontSize = 14,
            Padding = new Thickness(8, 6, 8, 6),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            SelectionBrush = UiKit.Brush(UiKit.Accent),
            Background = UiKit.Brush("#FF2B2B30"),
            BorderBrush = UiKit.Brush("#55FFFFFF"),
            BorderThickness = new Thickness(1)
        };

        var hint = new TextBlock
        {
            Text = Loc.Tr($"Lascia vuoto per ripristinare \"{original}\"", $"Leave empty to restore \"{original}\""),
            FontSize = 11.5,
            Foreground = UiKit.Brush("#99FFFFFF"),
            Margin = new Thickness(0, 6, 0, 0),
            MaxWidth = 320,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var cancel = new Button { Content = Loc.Tr("Annulla", "Cancel"), Style = UiKit.ButtonStyle(UiKit.Neutral), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = Loc.Tr("Salva", "Save"), Style = UiKit.ButtonStyle(UiKit.Accent), IsDefault = true };
        save.Click += (_, _) => DialogResult = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);

        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(_box);
        panel.Children.Add(hint);
        panel.Children.Add(buttons);
        Content = UiKit.Frame(this, panel);

        Loaded += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
        };
    }
}
