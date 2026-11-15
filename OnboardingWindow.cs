using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace GameDock;

/// <summary>Configurazione guidata mostrata al primo avvio (e richiamabile dal menu della dock).</summary>
internal sealed class OnboardingWindow : Window
{
    private const int PageCount = 5;

    private readonly DockConfig _config;
    private readonly ContentControl _page = new();
    private readonly StackPanel _dots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _back, _next;
    private readonly Style _checkStyle = GameScanDialog.CheckStyle();
    private int _index;
    private TextBlock? _skip;

    // Scelte dell'utente, applicate dalla dock alla fine
    public DockEdge Edge { get; private set; }
    public double IconSize { get; private set; }
    public bool AutoHide { get; private set; }
    public bool HideOnFullscreen { get; private set; }
    public bool Magnification { get; private set; }
    public bool StartWithWindows { get; private set; } = true;
    public List<FoundGame> Games { get; private set; } = new();
    public bool SeparateStores { get; private set; } = true;
    public bool GamePreview { get; private set; } = true;
    public string Language { get; private set; } = Loc.Language;
    public string? Monitor { get; private set; }

    public OnboardingWindow(DockConfig config)
    {
        _config = config;
        Edge = config.Edge;
        IconSize = config.IconSize;
        AutoHide = config.AutoHide;
        HideOnFullscreen = config.HideOnFullscreen;
        Magnification = config.Magnification;
        GamePreview = config.GamePreview;
        Monitor = config.Monitor;
        try { StartWithWindows = Autostart.IsEnabled || !config.OnboardingCompleted; } catch { }

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        Title = "GameDock";
        Icon = App.AppIcon;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        _page.Width = 560;
        _page.Height = 470;

        _back = new Button { Content = "Indietro", Style = RenameDialog.ButtonStyle("#FF3A3A40"), Margin = new Thickness(0, 0, 8, 0) };
        _next = new Button { Content = "Avanti", Style = RenameDialog.ButtonStyle("#FF0A84FF"), IsDefault = true };
        _back.Click += (_, _) => Go(_index - 1);
        _next.Click += (_, _) =>
        {
            if (_index == PageCount - 1) DialogResult = true;
            else Go(_index + 1);
        };

        var skip = _skip = new TextBlock
        {
            Text = Loc.Tr("Salta", "Skip"),
            Foreground = Brush("#80FFFFFF"),
            FontSize = 12.5,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 16, 0),
            ToolTip = Loc.Tr("Usa le impostazioni predefinite", "Use the default settings")
        };
        skip.MouseLeftButtonUp += (_, _) => DialogResult = true;

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(skip);
        buttons.Children.Add(_back);
        buttons.Children.Add(_next);

        var footer = new Grid { Margin = new Thickness(0, 18, 0, 0) };
        footer.Children.Add(_dots);
        footer.Children.Add(buttons);

        var panel = new StackPanel();
        panel.Children.Add(_page);
        panel.Children.Add(footer);

        var root = new Border
        {
            Child = panel,
            Padding = new Thickness(28, 26, 28, 22),
            Margin = new Thickness(20),
            CornerRadius = new CornerRadius(16),
            Background = Brush("#F71C1C21"),
            BorderBrush = Brush("#40FFFFFF"),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 3, Opacity = 0.55, Color = Colors.Black }
        };
        root.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is Border b && b == root) DragMove();
        };
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = true; e.Handled = true; }
        };
        Loaded += (_, _) => Activate();

        Go(0);
    }

    // ------------------------------------------------------------------ navigazione

    private void Go(int index)
    {
        _index = Math.Clamp(index, 0, PageCount - 1);
        var content = _index switch
        {
            0 => WelcomePage(),
            1 => PositionPage(),
            2 => GamesPage(),
            3 => BehaviourPage(),
            _ => DonePage()
        };
        content.Opacity = 0;
        content.RenderTransform = new TranslateTransform(18, 0);
        _page.Content = content;
        content.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
        ((TranslateTransform)content.RenderTransform).BeginAnimation(TranslateTransform.XProperty,
            new DoubleAnimation(0, TimeSpan.FromMilliseconds(260)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

        _back.Visibility = _index == 0 ? Visibility.Collapsed : Visibility.Visible;
        _next.Content = _index switch { 0 => Loc.Tr("Inizia", "Get started"), PageCount - 1 => Loc.Tr("Fine", "Done"), _ => Loc.Tr("Avanti", "Next") };
        _back.Content = Loc.Tr("Indietro", "Back");
        if (_skip != null) _skip.Text = Loc.Tr("Salta", "Skip");

        _dots.Children.Clear();
        for (int i = 0; i < PageCount; i++)
        {
            _dots.Children.Add(new Border
            {
                Width = i == _index ? 18 : 7,
                Height = 7,
                CornerRadius = new CornerRadius(3.5),
                Margin = new Thickness(0, 0, 6, 0),
                Background = i == _index ? Brush("#FF0A84FF") : Brush("#40FFFFFF")
            });
        }
    }

    // ------------------------------------------------------------------ pagine

    private FrameworkElement WelcomePage()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var logo = new Image { Source = App.AppIconLarge, Width = 112, Height = 112, Margin = new Thickness(0, 0, 0, 18) };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        panel.Children.Add(logo);
        panel.Children.Add(Heading(Loc.Tr("Benvenuto in GameDock", "Welcome to GameDock"), center: true));
        panel.Children.Add(Text(Loc.Tr("La tua dock in stile macOS per Windows, pensata per i giochi.\n" +
                                "In pochi passaggi scegli dove metterla, aggiungi i giochi installati e decidi come deve comportarsi.",
                                "Your macOS-style dock for Windows, built for games.\n" +
                                "In a few steps choose where to place it, add your installed games and decide how it should behave."),
            center: true, margin: new Thickness(30, 10, 30, 0)));

        // Scelta della lingua: aggiorna subito tutta la procedura
        var languages = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 20, 0, 0) };
        foreach (var (code, label) in new[] { (Loc.Italian, "Italiano"), (Loc.English, "English") })
        {
            string lang = code;
            bool selected = Loc.Language == code;
            var pill = new Border
            {
                Padding = new Thickness(16, 6, 16, 7),
                Margin = new Thickness(4, 0, 4, 0),
                CornerRadius = new CornerRadius(8),
                Cursor = Cursors.Hand,
                Background = selected ? Brush("#FF0A84FF") : Brush("#FF2C2C32"),
                Child = new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 13 }
            };
            pill.MouseLeftButtonUp += (_, _) =>
            {
                Loc.Language = lang;
                Language = lang;
                Go(_index);
            };
            languages.Children.Add(pill);
        }
        panel.Children.Add(languages);
        panel.Children.Add(new TextBlock
        {
            Text = Loc.Tr($"Versione {App.VersionText}", $"Version {App.VersionText}"),
            Foreground = Brush("#59FFFFFF"),
            FontSize = 11.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 22, 0, 0)
        });
        return panel;
    }

    private FrameworkElement PositionPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading(Loc.Tr("Dove vuoi la dock?", "Where do you want the dock?")));
        panel.Children.Add(Text(Loc.Tr("Potrai spostarla in qualsiasi momento trascinandone lo sfondo verso un altro lato dello schermo.", "You can move it at any time by dragging its background to another edge of the screen."),
            margin: new Thickness(0, 6, 0, 16)));

        var edges = new WrapPanel();
        foreach (var (edge, label) in new[]
                 {
                     (DockEdge.Bottom, Loc.Tr("In basso", "Bottom")), (DockEdge.Left, Loc.Tr("A sinistra", "Left")),
                     (DockEdge.Right, Loc.Tr("A destra", "Right")), (DockEdge.Top, Loc.Tr("In alto", "Top"))
                 })
        {
            var e = edge;
            edges.Children.Add(Choice(ScreenPreview(edge), label, Edge == edge, () => { Edge = e; Go(_index); }));
        }
        panel.Children.Add(edges);

        var monitors = Monitors.All();
        if (monitors.Count > 1)
        {
            panel.Children.Add(Subtitle(Loc.Tr("Schermo", "Display"), new Thickness(0, 16, 0, 8)));
            var current = Monitors.Find(Monitor);
            var screens = new WrapPanel();
            for (int i = 0; i < monitors.Count; i++)
            {
                var m = monitors[i];
                bool selected = m.Handle == current.Handle;
                var pill = new Border
                {
                    Padding = new Thickness(14, 6, 14, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    CornerRadius = new CornerRadius(8),
                    Cursor = Cursors.Hand,
                    Background = selected ? Brush("#FF0A84FF") : Brush("#FF2C2C32"),
                    Child = new TextBlock { Text = Monitors.Label(m, i), Foreground = Brushes.White, FontSize = 13 }
                };
                pill.MouseLeftButtonUp += (_, _) => { Monitor = m.IsPrimary ? null : m.DeviceName; Go(_index); };
                screens.Children.Add(pill);
            }
            panel.Children.Add(screens);
        }

        panel.Children.Add(Subtitle(Loc.Tr("Dimensione delle icone", "Icon size"), new Thickness(0, 18, 0, 8)));
        var sizes = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (size, label) in new[] { (40.0, Loc.Tr("Piccole", "Small")), (52.0, Loc.Tr("Medie", "Medium")), (64.0, Loc.Tr("Grandi", "Large")), (80.0, Loc.Tr("Molto grandi", "Extra large")) })
        {
            double s = size;
            bool selected = Math.Abs(IconSize - size) < 0.5;
            var pill = new Border
            {
                Padding = new Thickness(14, 6, 14, 7),
                Margin = new Thickness(0, 0, 8, 0),
                CornerRadius = new CornerRadius(8),
                Cursor = Cursors.Hand,
                Background = selected ? Brush("#FF0A84FF") : Brush("#FF2C2C32"),
                Child = new TextBlock { Text = label, Foreground = Brushes.White, FontSize = 13 }
            };
            pill.MouseLeftButtonUp += (_, _) => { IconSize = s; Go(_index); };
            sizes.Children.Add(pill);
        }
        panel.Children.Add(sizes);
        return panel;
    }

    private FrameworkElement GamesPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading(Loc.Tr("Aggiungi i tuoi giochi", "Add your games")));
        panel.Children.Add(Text(Loc.Tr("GameDock trova i giochi installati con Steam, Epic Games, GOG, Xbox (Game Pass) e Hydra Launcher. " +
                                "Si avviano tramite il loro launcher, così ore di gioco e obiettivi restano registrati.",
                                "GameDock finds games installed with Steam, Epic Games, GOG, Xbox (Game Pass) and Hydra Launcher. " +
                                "They launch through their own launcher, so playtime and achievements keep being tracked."),
            margin: new Thickness(0, 6, 0, 18)));

        var stores = new WrapPanel { Margin = new Thickness(0, 0, 0, 22) };
        foreach (var (store, color) in new[]
                 {
                     ("Steam", "#FF1B6FA8"), ("Epic Games", "#FF4A4A52"), ("GOG", "#FF86328A"),
                     ("Xbox", "#FF107C10"), ("Hydra", "#FF0F8A80")
                 })
        {
            stores.Children.Add(new Border
            {
                Background = Brush(color),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 3, 10, 4),
                Margin = new Thickness(0, 0, 8, 8),
                Child = new TextBlock { Text = store, Foreground = Brushes.White, FontSize = 12.5 }
            });
        }
        panel.Children.Add(stores);

        var scan = new Button
        {
            Content = Games.Count == 0 ? Loc.Tr("Cerca giochi installati…", "Find installed games…") : Loc.Tr("Cambia selezione…", "Change selection…"),
            Style = RenameDialog.ButtonStyle("#FF0A84FF"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(20, 9, 20, 10)
        };
        scan.Click += (_, _) =>
        {
            var dialog = new GameScanDialog(_config.Items) { Owner = this };
            if (dialog.ShowDialog() == true)
            {
                Games = dialog.Selected;
                SeparateStores = dialog.SeparateStores;
            }
            Go(_index);
        };
        panel.Children.Add(scan);

        panel.Children.Add(Text(Games.Count == 0
                ? Loc.Tr("Puoi anche saltare questo passaggio: la scansione è sempre disponibile dal menu della dock (clic destro).", "You can also skip this step: the scan is always available from the dock menu (right-click).")
                : Loc.Tr($"✓  {Games.Count} giochi pronti per essere aggiunti alla dock.", $"✓  {Games.Count} games ready to be added to the dock."),
            margin: new Thickness(0, 14, 0, 0),
            color: Games.Count == 0 ? "#99FFFFFF" : "#FF5EE08A"));
        return panel;
    }

    private FrameworkElement BehaviourPage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading(Loc.Tr("Come deve comportarsi?", "How should it behave?")));
        panel.Children.Add(Text(Loc.Tr("Puoi cambiare tutto più avanti con un clic destro sulla dock.", "You can change everything later with a right-click on the dock."),margin: new Thickness(0, 6, 0, 16)));

        panel.Children.Add(Toggle(Loc.Tr("Nascondi automaticamente", "Auto-hide"),
            Loc.Tr("La dock scorre fuori dallo schermo quando non la usi; un piccolo indicatore sul bordo mostra dove richiamarla.", "The dock slides off screen when you're not using it; a small indicator on the edge shows where to bring it back."),
            AutoHide, v => AutoHide = v));
        panel.Children.Add(Toggle(Loc.Tr("Nascondi con app a schermo intero", "Hide with fullscreen apps"),
            Loc.Tr("Sparisce durante giochi, video e browser a schermo intero.", "Disappears during fullscreen games, videos and browsers."),
            HideOnFullscreen, v => HideOnFullscreen = v));
        panel.Children.Add(Toggle(Loc.Tr("Ingrandimento al passaggio", "Magnify on hover"),
            Loc.Tr("Le icone si ingrandiscono sotto il mouse, come su macOS.", "Icons grow under the mouse, like on macOS."),
            Magnification, v => Magnification = v));
        panel.Children.Add(Toggle(Loc.Tr("Anteprima del gioco", "Game preview"),
            Loc.Tr("Tieni il mouse su un gioco per un secondo per vederne copertina e informazioni.", "Hold the mouse over a game for a second to see its cover and details."),
            GamePreview, v => GamePreview = v));
        panel.Children.Add(Toggle(Loc.Tr("Avvia con Windows", "Start with Windows"),
            Loc.Tr("GameDock parte da solo quando accedi.", "GameDock starts automatically when you sign in."),
            StartWithWindows, v => StartWithWindows = v));
        return panel;
    }

    private FrameworkElement DonePage()
    {
        var panel = new StackPanel();
        panel.Children.Add(Heading(Loc.Tr("Tutto pronto!", "All set!")));
        panel.Children.Add(Text(Loc.Tr("Qualche trucco per iniziare:", "A few tips to get started:"),margin: new Thickness(0, 6, 0, 14)));

        foreach (var (title, text) in new[]
                 {
                     (Loc.Tr("Aggiungi", "Add"), Loc.Tr("Trascina sulla dock giochi, programmi, cartelle o link dal browser.", "Drag games, apps, folders or browser links onto the dock.")),
                     (Loc.Tr("Organizza", "Organize"), Loc.Tr("Trascina le icone per riordinarle; clic destro → Aggiungi divisore per creare gruppi.", "Drag icons to reorder them; right-click → Add divider to create groups.")),
                     (Loc.Tr("Rimuovi", "Remove"), Loc.Tr("Trascina un'icona fuori dalla dock e rilascia: sparisce in una nuvoletta.", "Drag an icon out of the dock and release: it vanishes in a puff.")),
                     (Loc.Tr("Personalizza", "Customize"), Loc.Tr("Clic destro su un gioco per rinominarlo o cambiarne l'icona (anche da Steam).", "Right-click a game to rename it or change its icon (also from Steam).")),
                     (Loc.Tr("Anteprima", "Preview"), Loc.Tr("Tieni il mouse su un gioco per un secondo: compaiono copertina e informazioni.", "Hold the mouse over a game for a second: its cover and details appear.")),
                     (Loc.Tr("Richiama", "Reveal"), AutoHide
                         ? Loc.Tr("Porta il mouse sul bordo dello schermo, vicino all'indicatore, per far comparire la dock.", "Move the mouse to the screen edge, near the indicator, to bring up the dock.")
                         : Loc.Tr("La dock resta sempre visibile sul bordo che hai scelto.", "The dock stays visible on the edge you chose."))
                 })
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var t = new TextBlock { Text = title, Foreground = Brush("#FF8FB8FF"), FontSize = 13.5, FontWeight = FontWeights.SemiBold };
            var d = new TextBlock { Text = text, Foreground = Brush("#D9FFFFFF"), FontSize = 13.5, TextWrapping = TextWrapping.Wrap };
            Grid.SetColumn(d, 1);
            row.Children.Add(t);
            row.Children.Add(d);
            panel.Children.Add(row);
        }
        panel.Children.Add(Text(Loc.Tr("Per rivedere questa procedura: clic destro sulla dock → Configurazione guidata.", "To see this again: right-click the dock → Setup wizard."),
            margin: new Thickness(0, 12, 0, 0), color: "#80FFFFFF"));
        return panel;
    }

    // ------------------------------------------------------------------ elementi grafici

    private static TextBlock Heading(string text, bool center = false) => new()
    {
        Text = text,
        FontSize = 24,
        FontWeight = FontWeights.SemiBold,
        Foreground = Brushes.White,
        HorizontalAlignment = center ? HorizontalAlignment.Center : HorizontalAlignment.Left
    };

    private static TextBlock Subtitle(string text, Thickness margin) => new()
    {
        Text = text,
        FontSize = 14,
        FontWeight = FontWeights.SemiBold,
        Foreground = Brushes.White,
        Margin = margin
    };

    private static TextBlock Text(string text, bool center = false, Thickness? margin = null, string color = "#B3FFFFFF") => new()
    {
        Text = text,
        FontSize = 13.5,
        LineHeight = 20,
        Foreground = Brush(color),
        TextWrapping = TextWrapping.Wrap,
        TextAlignment = center ? TextAlignment.Center : TextAlignment.Left,
        Margin = margin ?? new Thickness(0)
    };

    private Border Choice(UIElement preview, string label, bool selected, Action onClick)
    {
        var stack = new StackPanel();
        stack.Children.Add(preview);
        stack.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = Brushes.White,
            FontSize = 12.5,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 8, 0, 0)
        });
        var card = new Border
        {
            Child = stack,
            Padding = new Thickness(10),
            Margin = new Thickness(0, 0, 10, 0),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(2),
            BorderBrush = selected ? Brush("#FF0A84FF") : Brush("#1FFFFFFF"),
            Background = selected ? Brush("#260A84FF") : Brush("#FF242428"),
            Cursor = Cursors.Hand
        };
        card.MouseLeftButtonUp += (_, _) => onClick();
        return card;
    }

    /// <summary>Miniatura di uno schermo con la dock sul lato indicato.</summary>
    private static UIElement ScreenPreview(DockEdge edge)
    {
        var canvas = new Canvas { Width = 104, Height = 64 };
        var screen = new Border
        {
            Width = 104,
            Height = 64,
            CornerRadius = new CornerRadius(5),
            Background = new LinearGradientBrush(Color.FromRgb(0x3A, 0x2F, 0x7A), Color.FromRgb(0x1A, 0x1A, 0x2E), 60)
        };
        canvas.Children.Add(screen);

        bool horizontal = edge is DockEdge.Bottom or DockEdge.Top;
        var bar = new Rectangle
        {
            Width = horizontal ? 52 : 9,
            Height = horizontal ? 9 : 36,
            RadiusX = 3,
            RadiusY = 3,
            Fill = new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF))
        };
        (double x, double y) = edge switch
        {
            DockEdge.Bottom => (26.0, 51.0),
            DockEdge.Top => (26.0, 4.0),
            DockEdge.Left => (4.0, 14.0),
            _ => (91.0, 14.0)
        };
        Canvas.SetLeft(bar, x);
        Canvas.SetTop(bar, y);
        canvas.Children.Add(bar);
        return canvas;
    }

    private FrameworkElement Toggle(string title, string description, bool value, Action<bool> set)
    {
        var check = new CheckBox { IsChecked = value, Style = _checkStyle, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        check.Checked += (_, _) => set(true);
        check.Unchecked += (_, _) => set(false);

        var texts = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        texts.Children.Add(new TextBlock { Text = title, Foreground = Brushes.White, FontSize = 14, FontWeight = FontWeights.SemiBold });
        texts.Children.Add(new TextBlock { Text = description, Foreground = Brush("#99FFFFFF"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(texts, 1);
        grid.Children.Add(check);
        grid.Children.Add(texts);

        var row = new Border
        {
            Child = grid,
            Padding = new Thickness(14, 11, 14, 12),
            Margin = new Thickness(0, 0, 0, 8),
            CornerRadius = new CornerRadius(10),
            Background = Brush("#FF242428"),
            Cursor = Cursors.Hand
        };
        row.MouseLeftButtonUp += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject d && IsInside(d, check)) return;
            check.IsChecked = check.IsChecked != true;
        };
        return row;
    }

    private static bool IsInside(DependencyObject d, DependencyObject ancestor)
    {
        for (var x = d; x != null; x = x is Visual ? VisualTreeHelper.GetParent(x) : LogicalTreeHelper.GetParent(x))
            if (x == ancestor) return true;
        return false;
    }

    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}
