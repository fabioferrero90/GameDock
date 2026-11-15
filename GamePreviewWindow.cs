using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GameDock;

/// <summary>
/// Schermata di anteprima di un gioco: parte dal bordo su cui si trova la dock e sfuma verso il desktop.
/// Non riceve mai il mouse né il focus (finestra "trasparente" per i clic).
/// </summary>
internal sealed class GamePreviewWindow : Window
{
    private const int WS_EX_TRANSPARENT = 0x20, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x80000;

    private readonly Grid _root = new();
    private readonly Image _hero = new() { Stretch = Stretch.UniformToFill };
    private readonly Border _shade = new();
    private readonly Grid _content = new();
    private readonly TranslateTransform _slide = new();
    private bool _hiding;

    public GamePreviewWindow()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Focusable = false;
        IsHitTestVisible = false;
        Title = "GameDock preview";
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        RenderOptions.SetBitmapScalingMode(_hero, BitmapScalingMode.HighQuality);
        _root.ClipToBounds = true; // l'immagine in "UniformToFill" sborda: va tagliata ai bordi della finestra
        _root.Children.Add(_hero);
        _root.Children.Add(_shade);
        _content.RenderTransform = _slide;
        _root.Children.Add(_content);
        Content = _root;
        Opacity = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        int ex = Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(hwnd, Native.GWL_EXSTYLE,
            ex | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW);
    }

    /// <param name="workArea">Area di lavoro dello schermo (DIP).</param>
    /// <param name="dockReach">Spazio occupato dalla dock a partire dal bordo (DIP): il contenuto parte oltre.</param>
    /// <param name="anchor">Coordinata lungo il bordo (DIP, schermo) dell'icona del gioco.</param>
    public void ShowFor(GameInfo info, DockEdge edge, Rect workArea, double dockReach, double anchor, string? footer = null)
    {
        _hiding = false;
        Prepare(info, edge, workArea, dockReach, anchor, footer);

        if (!IsVisible) Show();
        BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(240)));
        var from = edge switch { DockEdge.Bottom => (0.0, 36.0), DockEdge.Top => (0.0, -36.0), DockEdge.Left => (-36.0, 0.0), _ => (36.0, 0.0) };
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        _slide.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from.Item1, 0, TimeSpan.FromMilliseconds(340)) { EasingFunction = ease });
        _slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from.Item2, 0, TimeSpan.FromMilliseconds(340)) { EasingFunction = ease });
    }

    /// <summary>Dimensiona la finestra e costruisce lo sfondo e il contenuto, senza mostrarla.</summary>
    internal void Prepare(GameInfo info, DockEdge edge, Rect workArea, double dockReach, double anchor, string? footer = null)
    {
        bool horizontal = edge is DockEdge.Bottom or DockEdge.Top;

        // Dimensioni e posizione della finestra, attaccata al bordo della dock
        double thickness = horizontal ? Math.Min(workArea.Height * 0.66, 680) : Math.Min(workArea.Width * 0.52, 940);
        thickness = Math.Max(thickness, dockReach + 380);
        switch (edge)
        {
            case DockEdge.Bottom: Left = workArea.Left; Width = workArea.Width; Height = thickness; Top = workArea.Bottom - thickness; break;
            case DockEdge.Top: Left = workArea.Left; Width = workArea.Width; Height = thickness; Top = workArea.Top; break;
            case DockEdge.Left: Left = workArea.Left; Top = workArea.Top; Height = workArea.Height; Width = thickness; break;
            default: Top = workArea.Top; Height = workArea.Height; Width = thickness; Left = workArea.Right - thickness; break;
        }

        // Sfondo: immagine larga del gioco che sfuma dal bordo verso l'interno dello schermo
        _hero.Source = Load(info.HeroPath, 1920);
        // Coordinate assolute della finestra: con "UniformToFill" l'immagine è più grande della finestra
        // e una sfumatura relativa all'immagine finirebbe fuori dalla parte visibile
        var (start, end) = edge switch
        {
            DockEdge.Bottom => (new Point(0, Height), new Point(0, 0)),
            DockEdge.Top => (new Point(0, 0), new Point(0, Height)),
            DockEdge.Left => (new Point(0, 0), new Point(Width, 0)),
            _ => (new Point(Width, 0), new Point(0, 0))
        };
        var fade = new LinearGradientBrush { StartPoint = start, EndPoint = end, MappingMode = BrushMappingMode.Absolute };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0xE0, 0, 0, 0), 0.35));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1));
        _hero.OpacityMask = fade;
        _hero.Opacity = 0.9;

        // Velo scuro per la leggibilità del testo, con la stessa sfumatura
        var shade = new LinearGradientBrush { StartPoint = start, EndPoint = end, MappingMode = BrushMappingMode.Absolute };
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xE6, 0x0C, 0x0C, 0x12), 0));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0xA0, 0x0C, 0x0C, 0x12), 0.45));
        shade.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0x0C, 0x0C, 0x12), 1));
        _shade.Background = shade;

        BuildContent(info, edge, dockReach, anchor, horizontal, footer);
    }

    public void FadeOut()
    {
        if (!IsVisible || _hiding) return;
        _hiding = true;
        var anim = new DoubleAnimation(0, TimeSpan.FromMilliseconds(170));
        anim.Completed += (_, _) => { if (_hiding) Hide(); };
        BeginAnimation(OpacityProperty, anim);
    }

    // ------------------------------------------------------------------ contenuto

    private void BuildContent(GameInfo info, DockEdge edge, double dockReach, double anchor, bool horizontal, string? footer)
    {
        _content.Children.Clear();
        _content.ColumnDefinitions.Clear();
        const double coverW = 190, coverH = 285, contentWidth = 760;

        var cover = new Border
        {
            Width = coverW,
            Height = coverH,
            CornerRadius = new CornerRadius(12),
            Background = new ImageBrush(Load(info.CoverPath, 420)) { Stretch = Stretch.UniformToFill },
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 6, Opacity = 0.6, Color = Colors.Black },
            VerticalAlignment = VerticalAlignment.Bottom
        };

        var infoPanel = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(26, 0, 0, 4) };
        infoPanel.Children.Add(new TextBlock
        {
            Text = info.Name,
            FontSize = 32,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            TextWrapping = TextWrapping.Wrap
        });

        string year = ExtractYear(info.ReleaseDate);
        string meta = string.Join("  ·  ", new[] { year, info.Developer, info.Publisher != info.Developer ? info.Publisher : "" }
            .Where(s => !string.IsNullOrWhiteSpace(s)));
        if (meta.Length > 0)
            infoPanel.Children.Add(new TextBlock { Text = meta, FontSize = 14, Foreground = Brush(0xCC, 0xFF, 0xFF, 0xFF), Margin = new Thickness(0, 6, 0, 0) });

        var chips = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
        if (info.Metacritic is int score)
        {
            byte r = score >= 75 ? (byte)0x34 : score >= 50 ? (byte)0xE6 : (byte)0xE0;
            byte g = score >= 75 ? (byte)0xC7 : score >= 50 ? (byte)0xB0 : (byte)0x45;
            byte b = score >= 75 ? (byte)0x59 : score >= 50 ? (byte)0x2E : (byte)0x45;
            chips.Children.Add(Chip($"Metacritic {score}", Color.FromRgb(r, g, b), Brushes.White, bold: true));
        }
        foreach (var genre in info.Genres)
            chips.Children.Add(Chip(genre, Color.FromArgb(0x38, 0xFF, 0xFF, 0xFF), Brushes.White, bold: false));
        if (chips.Children.Count > 0) infoPanel.Children.Add(chips);

        if (info.Description.Length > 0)
        {
            infoPanel.Children.Add(new TextBlock
            {
                Text = info.Description,
                FontSize = 14.5,
                LineHeight = 21,
                MaxHeight = 21 * 4 + 2,
                TextTrimming = TextTrimming.WordEllipsis,
                TextWrapping = TextWrapping.Wrap,
                Foreground = Brush(0xE0, 0xFF, 0xFF, 0xFF),
                Margin = new Thickness(0, 14, 0, 0)
            });
        }
        infoPanel.Children.Add(new TextBlock
        {
            Text = footer ?? Loc.Tr("Clic sull'icona per giocare", "Click the icon to play"),
            FontSize = 12.5,
            Foreground = Brush(0x99, 0xFF, 0xFF, 0xFF),
            Margin = new Thickness(0, 14, 0, 0)
        });

        _content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(infoPanel, 1);
        _content.Children.Add(cover);
        _content.Children.Add(infoPanel);
        _content.Width = horizontal ? contentWidth : Math.Max(420, Width - dockReach - 60);
        _content.MaxHeight = horizontal ? Height - dockReach - 30 : double.PositiveInfinity;

        // Posizione: oltre la dock, allineato all'icona lungo il bordo
        const double gap = 26;
        if (horizontal)
        {
            double x = Math.Clamp(anchor - Left - contentWidth / 2, 40, Math.Max(40, Width - contentWidth - 40));
            _content.HorizontalAlignment = HorizontalAlignment.Left;
            _content.VerticalAlignment = edge == DockEdge.Bottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            _content.Margin = edge == DockEdge.Bottom
                ? new Thickness(x, 0, 0, dockReach + gap)
                : new Thickness(x, dockReach + gap, 0, 0);
        }
        else
        {
            double y = Math.Clamp(anchor - Top - coverH / 2 - 40, 40, Math.Max(40, Height - coverH - 220));
            _content.VerticalAlignment = VerticalAlignment.Top;
            _content.HorizontalAlignment = edge == DockEdge.Left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            _content.Margin = edge == DockEdge.Left
                ? new Thickness(dockReach + gap, y, 0, 0)
                : new Thickness(0, y, dockReach + gap, 0);
        }
    }

    private static Border Chip(string text, Color background, Brush foreground, bool bold) => new()
    {
        Background = new SolidColorBrush(background),
        CornerRadius = new CornerRadius(11),
        Padding = new Thickness(10, 3, 10, 4),
        Margin = new Thickness(0, 0, 8, 6),
        Child = new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            Foreground = foreground,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
        }
    };

    private static string ExtractYear(string date)
    {
        var m = System.Text.RegularExpressions.Regex.Match(date, @"\b(19|20)\d{2}\b");
        return m.Success ? m.Value : date;
    }

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Color.FromArgb(a, r, g, b));

    // Immagini già decodificate (le ultime aperte): ripassando su un gioco non si ridecodifica tutto
    private const int CacheSize = 12;
    private static readonly System.Collections.Generic.LinkedList<(string Key, ImageSource Image)> Cache = new();

    private static ImageSource? Load(string? path, int decodeWidth)
    {
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
        string key = $"{path}|{decodeWidth}";
        for (var node = Cache.First; node != null; node = node.Next)
        {
            if (node.Value.Key != key) continue;
            Cache.Remove(node);
            Cache.AddFirst(node);
            return node.Value.Image;
        }
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.DecodePixelWidth = decodeWidth;
            bmp.UriSource = new Uri(path);
            bmp.EndInit();
            bmp.Freeze();
            Cache.AddFirst((key, bmp));
            if (Cache.Count > CacheSize) Cache.RemoveLast();
            return bmp;
        }
        catch { return null; }
    }
}
