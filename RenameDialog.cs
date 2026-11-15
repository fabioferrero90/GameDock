using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace GameDock;

/// <summary>Piccola finestra scura per rinominare un elemento della dock.</summary>
internal sealed class RenameDialog : Window
{
    private readonly TextBox _box;

    public string Value => _box.Text.Trim();

    public RenameDialog(string current, string original)
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        Title = Loc.Tr("Rinomina", "Rename");
        Icon = App.AppIcon;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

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
            SelectionBrush = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF)),
            Background = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x30)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1)
        };

        var hint = new TextBlock
        {
            Text = Loc.Tr($"Lascia vuoto per ripristinare \"{original}\"", $"Leave empty to restore \"{original}\""),
            FontSize = 11.5,
            Foreground = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF)),
            Margin = new Thickness(0, 6, 0, 0),
            MaxWidth = 320,
            TextTrimming = TextTrimming.CharacterEllipsis
        };

        var cancel = new Button { Content = Loc.Tr("Annulla", "Cancel"), Style = ButtonStyle("#FF3A3A40"), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        var save = new Button { Content = Loc.Tr("Salva", "Save"),Style = ButtonStyle("#FF0A84FF"), IsDefault = true };
        save.Click += (_, _) => DialogResult = true;

        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);

        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(_box);
        panel.Children.Add(hint);
        panel.Children.Add(buttons);

        var root = new Border
        {
            Child = panel,
            Padding = new Thickness(18),
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0xF5, 0x1E, 0x1E, 0x22)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.5, Color = Colors.Black }
        };
        root.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is not TextBox) DragMove();
        };
        Content = root;

        Loaded += (_, _) =>
        {
            Activate();
            _box.Focus();
            _box.SelectAll();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
        };
    }

    internal static Style ButtonStyle(string background) => (Style)XamlReader.Parse($@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'>
  <Setter Property='Foreground' Value='White' />
  <Setter Property='Background' Value='{background}' />
  <Setter Property='FontSize' Value='13' />
  <Setter Property='Padding' Value='16,6' />
  <Setter Property='Cursor' Value='Hand' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='Button'>
        <Border Background='{{TemplateBinding Background}}' CornerRadius='7' Padding='{{TemplateBinding Padding}}'>
          <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' />
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
  <Style.Triggers>
    <Trigger Property='IsMouseOver' Value='True'>
      <Setter Property='Opacity' Value='0.85' />
    </Trigger>
  </Style.Triggers>
</Style>");
}
