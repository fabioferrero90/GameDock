using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace GameDock;

/// <summary>Riquadro che si apre dalla dock con il contenuto di una cartella.</summary>
internal sealed class FolderStackWindow : Window
{
    private const double Tile = 88, IconSize = 56;

    public DockItem Folder { get; }
    private readonly DockEdge _edge;
    private readonly Point _anchor;
    private readonly Rect _workArea;
    private readonly double _reach;
    private readonly ScaleTransform _scale = new(0.92, 0.92);
    private bool _closing;

    /// <param name="anchor">Centro dell'icona della cartella (DIP, schermo).</param>
    /// <param name="reach">Spazio occupato dalla dock dal bordo dello schermo (DIP).</param>
    public FolderStackWindow(DockItem folder, DockEdge edge, Point anchor, Rect workArea, double reach,
                             Action<DockItem> open, Func<DockItem, ContextMenu> menuFor)
    {
        Folder = folder;
        _edge = edge;
        _anchor = anchor;
        _workArea = workArea;
        _reach = reach;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        Title = folder.Name;

        var children = folder.Children!;
        int columns = children.Count <= 3 ? Math.Max(1, children.Count) : children.Count <= 8 ? 4 : 5;
        var grid = new WrapPanel { Width = columns * Tile };
        foreach (var child in children)
            grid.Children.Add(CreateTile(child, open, menuFor));

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = folder.Name,
            FontSize = 15,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White,
            Margin = new Thickness(6, 0, 6, 10),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        if (children.Count == 0)
        {
            panel.Children.Add(new TextBlock
            {
                Text = Loc.Tr("Cartella vuota: trascina qui sopra le icone della dock.", "Empty folder: drag dock icons onto it."),
                Foreground = UiKit.Brush("#B3FFFFFF"),
                FontSize = 12.5,
                Width = 220,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 0, 6, 4)
            });
        }
        else panel.Children.Add(grid);

        var card = new Border
        {
            Background = UiKit.Brush("#EB1C1C22"),
            BorderBrush = UiKit.Brush("#33FFFFFF"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(12, 12, 12, 10),
            Child = panel,
            Margin = new Thickness(18),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.5, Color = Colors.Black },
            RenderTransform = _scale
        };
        card.RenderTransformOrigin = edge switch
        {
            DockEdge.Bottom => new Point(0.5, 1),
            DockEdge.Top => new Point(0.5, 0),
            DockEdge.Left => new Point(0, 0.5),
            _ => new Point(1, 0.5)
        };
        Content = card;
        Opacity = 0;

        SourceInitialized += (_, _) =>
        {
            // Niente Alt+Tab
            var hwnd = new WindowInteropHelper(this).Handle;
            int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
            Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE, ex | Native.WS_EX_TOOLWINDOW);
        };
        SizeChanged += (_, _) => Place();
        Loaded += (_, _) =>
        {
            Place();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(150)));
            _scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            _scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            Activate();
        };
        Deactivated += (_, _) => FadeClose();
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) FadeClose(); };
    }

    private FrameworkElement CreateTile(DockItem item, Action<DockItem> open, Func<DockItem, ContextMenu> menuFor)
    {
        var image = new Image { Source = IconHelper.GetIcon(item.IconSource), Width = IconSize, Height = IconSize, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        double r = IconSize * MainWindow.IconCornerRatio;
        image.Clip = new RectangleGeometry(new Rect(0, 0, IconSize, IconSize), r, r);

        var content = new StackPanel();
        content.Children.Add(image);
        content.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = 11.5,
            Foreground = UiKit.Brush("#E6FFFFFF"),
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 30,
            Margin = new Thickness(0, 5, 0, 0)
        });

        var tile = new Border
        {
            Width = Tile - 4,
            Margin = new Thickness(2),
            Padding = new Thickness(6, 8, 6, 6),
            CornerRadius = new CornerRadius(10),
            Background = Brushes.Transparent,
            Child = content,
            Cursor = Cursors.Hand
        };
        tile.MouseEnter += (_, _) => tile.Background = UiKit.Brush("#26FFFFFF");
        tile.MouseLeave += (_, _) => tile.Background = Brushes.Transparent;
        tile.MouseLeftButtonUp += (_, _) =>
        {
            FadeClose();
            open(item);
        };
        tile.MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            var menu = menuFor(item);
            menu.PlacementTarget = tile;
            menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            menu.IsOpen = true;
        };
        return tile;
    }

    /// <summary>Accanto alla dock, centrato sull'icona della cartella e dentro lo schermo.</summary>
    private void Place()
    {
        double w = ActualWidth, h = ActualHeight;
        double x, y;
        switch (_edge)
        {
            case DockEdge.Bottom: x = _anchor.X - w / 2; y = _workArea.Bottom - _reach - h + 18; break;
            case DockEdge.Top: x = _anchor.X - w / 2; y = _workArea.Top + _reach - 18; break;
            case DockEdge.Left: x = _workArea.Left + _reach - 18; y = _anchor.Y - h / 2; break;
            default: x = _workArea.Right - _reach - w + 18; y = _anchor.Y - h / 2; break;
        }
        Left = Math.Clamp(x, _workArea.Left, Math.Max(_workArea.Left, _workArea.Right - w));
        Top = Math.Clamp(y, _workArea.Top, Math.Max(_workArea.Top, _workArea.Bottom - h));
    }

    /// <summary>Chiude con dissolvenza (non mentre è aperto un menu contestuale del riquadro).</summary>
    public void FadeClose()
    {
        if (_closing) return;
        if (Mouse.Captured is ContextMenu || ContextMenuOpen) return;
        _closing = true;
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(120));
        anim.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, anim);
    }

    /// <summary>Impostato da chi apre un menu contestuale sul riquadro, che altrimenti lo farebbe chiudere.</summary>
    public bool ContextMenuOpen { get; set; }
}
