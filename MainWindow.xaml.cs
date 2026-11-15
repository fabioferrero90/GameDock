using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace GameDock;

public partial class MainWindow : Window
{
    private const double Pad = 8;            // spazio interno della mensola
    private const double EdgeGap = 6;        // distanza della dock dal bordo dello schermo
    private const double Spacing = 6;        // spazio tra le icone
    private const double DividerLength = 18;
    private const double MaxScale = 1.7;     // ingrandimento massimo stile macOS
    public const double IconCornerRatio = 0.16; // raggio degli angoli delle icone rispetto al lato
    private const double HotZone = 3;        // px dal bordo che richiamano la dock
    private const int HideDelayMs = 700;
    private const int ShowDelayMs = 80;

    private static readonly Brush HitBrush = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));

    // Finestre della shell che coprono lo schermo ma non sono app a schermo intero (desktop, Start, Alt+Tab...)
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland", "Windows.UI.Core.CoreWindow",
        "XamlExplorerHostIslandWindow", "ForegroundStaging", "MultitaskingViewFrame",
        "TaskListThumbnailWnd", "#32768", "Xaml_WindowedPopupClass"
    };

    private sealed class Cell
    {
        public required DockItem Item;
        public required Grid Root;
        public Border? Hit;
        public TranslateTransform? Bounce;
        public double Scale = 1;
        public double BaseLength;
        public double BaseCenter;
    }

    private readonly DockConfig _config;
    private readonly List<Cell> _cells = new();
    private readonly HashSet<Cell> _removing = new();
    private readonly DispatcherTimer _timer;
    private readonly uint _pid = (uint)Environment.ProcessId;

    private IntPtr _hwnd;
    private Matrix _fromDevice = Matrix.Identity;

    private bool _fullscreenHidden;
    private bool _windowVisible = true;
    private bool _shown;
    private DateTime _outsideSince = DateTime.MaxValue;
    private DateTime _hotSince = DateTime.MaxValue;

    private int _openMenus;
    private bool _edgeDragging;
    private Point _edgeDragStart;

    private bool _exiting;
    private double _alongOffset;     // spostamento lungo la dock dovuto all'ingrandimento
    private Cell? _labelCell;

    private Cell? _pressCell;
    private Point _pressPoint;
    private Cell? _dragCell;
    private bool _internalDrag;
    private bool _droppedInside;
    private bool _externalDragOver;
    private Border? _placeholder;
    private int _placeholderIndex = -1;

    public MainWindow(DockConfig config)
    {
        _config = config;
        InitializeComponent();

        _shown = !_config.AutoHide;

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _timer.Tick += OnTick;

        Shelf.MouseLeftButtonDown += Shelf_MouseLeftButtonDown;
        Shelf.MouseMove += Shelf_MouseMove;
        Shelf.MouseLeftButtonUp += (_, _) => EndEdgeDrag();
        Shelf.LostMouseCapture += (_, _) => EndEdgeDrag();

        DockRoot.MouseRightButtonUp += DockRoot_MouseRightButtonUp;
        DockRoot.MouseWheel += DockRoot_MouseWheel;
        ItemsHost.RenderTransform = _scrollTransform;
        DockRoot.DragEnter += DockRoot_DragOver;
        DockRoot.DragOver += DockRoot_DragOver;
        DockRoot.DragLeave += DockRoot_DragLeave;
        DockRoot.Drop += DockRoot_Drop;

        SystemParameters.StaticPropertyChanged += SystemParameters_Changed;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        Application.Current.SessionEnding += (_, _) => _exiting = true;

        ApplyLayout();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        // Niente Alt+Tab / taskbar
        int ex = Native.GetWindowLong(_hwnd, Native.GWL_EXSTYLE);
        Native.SetWindowLong(_hwnd, Native.GWL_EXSTYLE, (ex | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW);

        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
            _fromDevice = target.TransformFromDevice;

        ApplyLayout();
        _timer.Start();

        if (!_config.OnboardingCompleted)
            Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, ShowOnboarding);

        // Lavori in background (aggiornamenti, nuovi giochi): primo controllo dopo 15 s, poi ogni minuto
        _backgroundTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(15) };
        _backgroundTimer.Tick += OnBackgroundTick;
        _backgroundTimer.Start();
    }

    // ------------------------------------------------------------------ lavori in background

    private static readonly TimeSpan UpdateCheckEvery = TimeSpan.FromHours(24);
    private static readonly TimeSpan GameScanEvery = TimeSpan.FromMinutes(30);

    private DispatcherTimer? _backgroundTimer;
    private DateTime _lastGameScan = DateTime.MinValue;
    private bool _checkingUpdates, _scanningGames;

    private void OnBackgroundTick(object? sender, EventArgs e)
    {
        if (_backgroundTimer != null) _backgroundTimer.Interval = TimeSpan.FromMinutes(1);
        // Niente finestre o scansioni mentre si gioca a schermo intero o si sta usando la dock
        if (!_windowVisible || _openMenus > 0 || _internalDrag) return;

        if (_config.CheckForUpdates &&
            (_config.LastUpdateCheck is not { } last || DateTime.Now - last > UpdateCheckEvery))
            _ = CheckUpdatesAsync(manual: false);

        if (_config.AutoAddGames && DateTime.Now - _lastGameScan > GameScanEvery)
            _ = AutoAddGamesAsync();
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (_checkingUpdates) return;
        _checkingUpdates = true;
        try
        {
            var update = await Updater.CheckAsync();
            _config.LastUpdateCheck = DateTime.Now;
            Save();
            if (update == null)
            {
                if (manual) ShowInfo(Loc.Tr($"GameDock è aggiornato (versione {Updater.Current}).", $"GameDock is up to date (version {Updater.Current})."));
                return;
            }
            if (!manual && _config.SkippedVersion == update.Version.ToString()) return;

            var dialog = new UpdateDialog(update);
            _openMenus++;
            try { dialog.ShowDialog(); }
            finally { _openMenus = Math.Max(0, _openMenus - 1); }
            if (dialog.SkipVersion)
            {
                _config.SkippedVersion = update.Version.ToString();
                Save();
            }
        }
        catch (Exception ex)
        {
            App.Log($"Controllo aggiornamenti: {ex.Message}");
            if (manual) ShowInfo(Loc.Tr($"Impossibile controllare gli aggiornamenti:\n{ex.Message}", $"Couldn't check for updates:\n{ex.Message}"));
        }
        finally
        {
            _checkingUpdates = false;
        }
    }

    /// <summary>Giochi installati non ancora nella dock e non ignorati (rimossi a mano o già noti).</summary>
    private async Task<List<FoundGame>> FindNewGamesAsync()
    {
        var games = await Task.Run(GameScanner.ScanAll);
        var ignored = new HashSet<string>(_config.IgnoredGames, StringComparer.OrdinalIgnoreCase);
        return games.Where(g => !ignored.Contains(GameScanner.Key(g)) && !GameScanner.IsInDock(g, _config.Items)).ToList();
    }

    /// <summary>Aggiunge da sola alla dock i giochi installati dopo l'attivazione dell'opzione.</summary>
    private async Task AutoAddGamesAsync()
    {
        if (_scanningGames) return;
        _scanningGames = true;
        _lastGameScan = DateTime.Now;
        try
        {
            var fresh = await FindNewGamesAsync();
            if (fresh.Count == 0) return;
            App.Log($"Nuovi giochi installati: {string.Join(", ", fresh.Select(g => g.Name))}");
            AddGames(fresh, separateStores: false);
        }
        catch (Exception ex)
        {
            App.Log($"Aggiunta automatica dei giochi: {ex.Message}");
        }
        finally
        {
            _scanningGames = false;
        }
    }

    /// <summary>
    /// Attiva/disattiva l'aggiunta automatica. All'attivazione i giochi già installati ma non nella dock
    /// vengono segnati come "già visti": entreranno solo quelli installati da quel momento.
    /// </summary>
    private async Task SetAutoAddGamesAsync(bool enabled)
    {
        _config.AutoAddGames = enabled;
        if (enabled)
        {
            try
            {
                foreach (var game in await FindNewGamesAsync())
                    _config.IgnoredGames.Add(GameScanner.Key(game));
            }
            catch (Exception ex) { App.Log($"Aggiunta automatica dei giochi: {ex.Message}"); }
            _lastGameScan = DateTime.Now;
        }
        Save();
    }

    /// <summary>Toglie un elemento dalla dock ricordandolo, così l'aggiunta automatica non lo rimette.</summary>
    private void ForgetItem(DockItem item)
    {
        _config.Items.Remove(item);
        if (item.Kind != DockItemKind.App) return;
        string key = string.IsNullOrEmpty(item.Launch) ? item.Path : item.Launch;
        if (!_config.IgnoredGames.Contains(key, StringComparer.OrdinalIgnoreCase)) _config.IgnoredGames.Add(key);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        // La dock si chiude solo da "Esci da GameDock" (o allo spegnimento di Windows), non con Alt+F4
        if (!_exiting)
        {
            App.Log("Tentativo di chiusura della finestra ignorato (es. Alt+F4)");
            e.Cancel = true;
            return;
        }
        _timer.Stop();
        SystemParameters.StaticPropertyChanged -= SystemParameters_Changed;
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        ConfigStore.Save(_config);
        base.OnClosing(e);
    }

    private void SystemParameters_Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea))
            Dispatcher.BeginInvoke(ApplyLayout);
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e) => Dispatcher.BeginInvoke(() =>
    {
        if (PresentationSource.FromVisual(this)?.CompositionTarget is { } target)
            _fromDevice = target.TransformFromDevice;
        ApplyLayout();
    });

    private void Save() => ConfigStore.Save(_config);

    // ------------------------------------------------------------------ geometria

    private bool IsHorizontal => _config.Edge is DockEdge.Bottom or DockEdge.Top;
    private double BaseSize => _config.IconSize;
    private double MaxIcon => BaseSize * (_config.Magnification ? MaxScale : 1);
    private double ItemThickness => MaxIcon + 2 * Pad;
    private double ShelfThickness => BaseSize + 2 * Pad;
    private double WindowLength => IsHorizontal ? Width : Height;

    private HorizontalAlignment EdgeHA => _config.Edge switch
    {
        DockEdge.Left => HorizontalAlignment.Left,
        DockEdge.Right => HorizontalAlignment.Right,
        _ => HorizontalAlignment.Center
    };

    private VerticalAlignment EdgeVA => _config.Edge switch
    {
        DockEdge.Top => VerticalAlignment.Top,
        DockEdge.Bottom => VerticalAlignment.Bottom,
        _ => VerticalAlignment.Center
    };

    private Thickness EdgeThickness(double v) => _config.Edge switch
    {
        DockEdge.Bottom => new Thickness(0, 0, 0, v),
        DockEdge.Top => new Thickness(0, v, 0, 0),
        DockEdge.Left => new Thickness(v, 0, 0, 0),
        _ => new Thickness(0, 0, v, 0)
    };

    private double Along(Point p) => IsHorizontal ? p.X : p.Y;

    /// <summary>Distanza del punto (coordinate finestra) dal bordo dello schermo su cui sta la dock.</summary>
    private double EdgeDistance(Point p) => _config.Edge switch
    {
        DockEdge.Bottom => Height - p.Y,
        DockEdge.Top => p.Y,
        DockEdge.Left => p.X,
        _ => Width - p.X
    };

    private Point CursorScreen()
    {
        Native.GetCursorPos(out var p);
        return _fromDevice.Transform(new Point(p.X, p.Y));
    }

    private Point CursorInWindow()
    {
        var p = CursorScreen();
        return new Point(p.X - Left, p.Y - Top);
    }

    private Rect BoundsInSurface(FrameworkElement el)
    {
        if (!el.IsVisible) return Rect.Empty;
        return el.TransformToAncestor(Surface).TransformBounds(new Rect(el.RenderSize));
    }

    private bool IsInsideDock(Point p, double inflate)
    {
        var r = BoundsInSurface(DockRoot);
        if (r.IsEmpty) return false;
        r.Inflate(inflate, inflate);
        return r.Contains(p);
    }

    // Lunghezza della dock "a riposo": calcolata una volta in RebuildCells (usata più volte a ogni tick)
    private double _baseTotal;
    private double BaseTotal => _baseTotal;

    // ------------------------------------------------------------------ scorrimento (icone oltre la lunghezza dello schermo)

    private const double EndMargin = 24;
    private readonly TranslateTransform _scrollTransform = new();
    private double _scroll, _scrollTarget;

    private double MaxDockLength => WindowLength - 2 * EndMargin;
    private bool Overflow => BaseTotal > MaxDockLength;
    // Si può scorrere oltre le estremità: fino a quando la prima icona arriva a 1/4 dello schermo
    // dall'inizio, o l'ultima a 1/4 dello schermo dalla fine (coordinate finestra = area di lavoro).
    private double MinScroll => Math.Min(0, EndMargin + Pad - WindowLength / 4);
    private double MaxScroll => Math.Max(0, EndMargin + Pad + (BaseTotal - 2 * Pad) - WindowLength * 3 / 4);

    /// <summary>Scorrimento con la lista centrata nella dock (stessa parte nascosta alle due estremità).</summary>
    private double CenterScroll => Math.Clamp((BaseTotal - MaxDockLength) / 2, MinScroll, MaxScroll);

    private const int RecenterDelayMs = 400;
    private bool _wasOverflow;
    private DateTime _leftDockSince = DateTime.MaxValue;

    /// <summary>Posizione (coordinate finestra, lungo la dock) dell'inizio della prima icona, senza lo spostamento da ingrandimento.</summary>
    private double ContentStart(double total) =>
        Overflow ? (WindowLength - MaxDockLength) / 2 + Pad - _scroll : (WindowLength - total) / 2 + Pad;

    /// <summary>
    /// Se le icone non entrano, la dock prende tutta la lunghezza disponibile e ritaglia il contenuto
    /// lungo il bordo (non nel verso perpendicolare, dove servono spazio per ingrandimento e rimbalzo).
    /// </summary>
    private void UpdateOverflowLayout()
    {
        bool horiz = IsHorizontal;
        if (Overflow)
        {
            // Appena la lista diventa più lunga della dock parte centrata
            if (!_wasOverflow) _scroll = _scrollTarget = CenterScroll;
            _wasOverflow = true;
            _scroll = Math.Clamp(_scroll, MinScroll, MaxScroll);
            _scrollTarget = Math.Clamp(_scrollTarget, MinScroll, MaxScroll);
            double len = MaxDockLength, room = 800 + ItemThickness;
            if (horiz)
            {
                DockRoot.Width = len; DockRoot.Height = double.NaN;
                ItemsHost.HorizontalAlignment = HorizontalAlignment.Left;
                DockRoot.Clip = new RectangleGeometry(new Rect(0, -400, len, room));
            }
            else
            {
                DockRoot.Height = len; DockRoot.Width = double.NaN;
                ItemsHost.VerticalAlignment = VerticalAlignment.Top;
                DockRoot.Clip = new RectangleGeometry(new Rect(-400, 0, room, len));
            }
        }
        else
        {
            _wasOverflow = false;
            _scroll = _scrollTarget = 0;
            DockRoot.Width = DockRoot.Height = double.NaN;
            ItemsHost.HorizontalAlignment = EdgeHA;
            ItemsHost.VerticalAlignment = EdgeVA;
            DockRoot.Clip = null;
        }
    }

    private void DockRoot_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!Overflow) return;
        double step = (BaseSize + Spacing) * 1.5;
        _scrollTarget = Math.Clamp(_scrollTarget - e.Delta / 120.0 * step, MinScroll, MaxScroll);
        e.Handled = true;
    }

    /// <summary>
    /// Avvicina lo scorrimento al valore richiesto (movimento fluido, chiamato a ogni tick). Quando il mouse
    /// esce dalla dock la lista torna centrata.
    /// </summary>
    private void UpdateScroll(Point c, bool busy)
    {
        if (Overflow)
        {
            if (busy || IsInsideDock(c, 12)) _leftDockSince = DateTime.MaxValue;
            else if (_leftDockSince == DateTime.MaxValue) _leftDockSince = DateTime.Now;
            else if ((DateTime.Now - _leftDockSince).TotalMilliseconds > RecenterDelayMs) _scrollTarget = CenterScroll;
        }

        if (Math.Abs(_scrollTarget - _scroll) < 0.3) return;
        _scroll += (_scrollTarget - _scroll) * 0.35;
        if (Math.Abs(_scrollTarget - _scroll) < 0.3) _scroll = _scrollTarget;
        ComputeBaseCenters();
        UpdateCellSizes(IsInsideDock(c, 0) ? Along(c) : null);
    }

    private bool IsInHotZone(Point p)
    {
        double d = EdgeDistance(p);
        if (d < -1 || d > HotZone) return false;
        double span = Math.Max(Math.Min(BaseTotal, MaxDockLength) + 60, 200);
        return Math.Abs(Along(p) - WindowLength / 2) <= span / 2;
    }

    // ------------------------------------------------------------------ layout

    // ------------------------------------------------------------------ monitor

    private IntPtr _monitorHandle;

    /// <summary>Area di lavoro (DIP) del monitor su cui si trova la dock.</summary>
    private Rect DockWorkArea => WorkAreaOf(Monitors.Find(_config.Monitor));

    private Rect WorkAreaOf(MonitorInfo m) => new(
        _fromDevice.Transform(new Point(m.Work.Left, m.Work.Top)),
        _fromDevice.Transform(new Point(m.Work.Right, m.Work.Bottom)));

    private void SetMonitor(string? deviceName)
    {
        _config.Monitor = deviceName;
        Save();
        HidePreview();
        ApplyLayout();
    }

    private void ApplyLayout()
    {
        var monitor = Monitors.Find(_config.Monitor);
        _monitorHandle = monitor.Handle;
        var wa = WorkAreaOf(monitor);
        bool horiz = IsHorizontal;
        double extra = horiz ? Math.Max(48, BaseSize * 0.6) : 270; // spazio per etichetta e rimbalzo
        double thick = EdgeGap + ItemThickness + extra;

        switch (_config.Edge)
        {
            case DockEdge.Bottom: Left = wa.Left; Width = wa.Width; Height = thick; Top = wa.Bottom - thick; break;
            case DockEdge.Top: Left = wa.Left; Width = wa.Width; Height = thick; Top = wa.Top; break;
            case DockEdge.Left: Left = wa.Left; Top = wa.Top; Height = wa.Height; Width = thick; break;
            case DockEdge.Right: Top = wa.Top; Height = wa.Height; Width = thick; Left = wa.Right - thick; break;
        }

        DockRoot.HorizontalAlignment = EdgeHA;
        DockRoot.VerticalAlignment = EdgeVA;
        DockRoot.Margin = EdgeThickness(EdgeGap);

        Shelf.CornerRadius = new CornerRadius(Math.Min(20, ShelfThickness * 0.32));
        if (horiz)
        {
            Shelf.Width = double.NaN; Shelf.Height = ShelfThickness;
            Shelf.HorizontalAlignment = HorizontalAlignment.Stretch; Shelf.VerticalAlignment = EdgeVA;
            ItemsHost.Orientation = Orientation.Horizontal;
            ItemsHost.Margin = new Thickness(Pad, 0, Pad, 0);
        }
        else
        {
            Shelf.Height = double.NaN; Shelf.Width = ShelfThickness;
            Shelf.VerticalAlignment = VerticalAlignment.Stretch; Shelf.HorizontalAlignment = EdgeHA;
            ItemsHost.Orientation = Orientation.Vertical;
            ItemsHost.Margin = new Thickness(0, Pad, 0, Pad);
        }
        ItemsHost.HorizontalAlignment = EdgeHA;
        ItemsHost.VerticalAlignment = EdgeVA;

        // L'ombra segue la mensola
        ShelfShadow.CornerRadius = Shelf.CornerRadius;
        ShelfShadow.Width = Shelf.Width; ShelfShadow.Height = Shelf.Height;
        ShelfShadow.HorizontalAlignment = Shelf.HorizontalAlignment;
        ShelfShadow.VerticalAlignment = Shelf.VerticalAlignment;

        Indicator.HorizontalAlignment = EdgeHA;
        Indicator.VerticalAlignment = EdgeVA;
        Indicator.Margin = EdgeThickness(2);
        Indicator.Width = horiz ? 72 : 5;
        Indicator.Height = horiz ? 5 : 72;

        EmptyHint.Text = Loc.Tr("Trascina qui app, file e cartelle", "Drop apps, files and folders here");
        EmptyHint.LayoutTransform = horiz ? Transform.Identity
            : new RotateTransform(_config.Edge == DockEdge.Left ? -90 : 90);

        RebuildCells();
        SetShown(_shown || !_config.AutoHide || _edgeDragging, false);
    }

    private void RebuildCells()
    {
        RemovePlaceholder();
        ItemsHost.Children.Clear();
        _cells.Clear();

        foreach (var item in _config.Items)
        {
            var cell = item.Kind == DockItemKind.Divider ? CreateDividerCell(item) : CreateAppCell(item);
            _cells.Add(cell);
            ItemsHost.Children.Add(cell.Root);
        }

        bool empty = _cells.Count == 0;
        EmptyHint.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        DockRoot.MinWidth = empty && IsHorizontal ? 260 : 0;
        DockRoot.MinHeight = empty && !IsHorizontal ? 260 : 0;

        _baseTotal = 2 * Pad + _cells.Sum(c => c.BaseLength);
        UpdateOverflowLayout();
        ComputeBaseCenters();
        UpdateCellSizes(null);
    }

    private Cell CreateAppCell(DockItem item)
    {
        var image = new Image { Source = IconHelper.GetIcon(item.IconSource), Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        // Angoli leggermente arrotondati, proporzionali alla dimensione (seguono l'ingrandimento)
        image.SizeChanged += (_, e) =>
        {
            double r = Math.Min(e.NewSize.Width, e.NewSize.Height) * IconCornerRatio;
            image.Clip = new RectangleGeometry(new Rect(e.NewSize), r, r);
        };

        var bounce = new TranslateTransform();
        var hit = new Border
        {
            Background = HitBrush,
            CornerRadius = new CornerRadius(8),
            Child = image,
            HorizontalAlignment = EdgeHA,
            VerticalAlignment = EdgeVA,
            Margin = EdgeThickness(Pad),
            RenderTransform = bounce
        };

        var root = new Grid();
        root.Children.Add(hit);
        var cell = new Cell { Item = item, Root = root, Hit = hit, Bounce = bounce, BaseLength = BaseSize + Spacing };
        root.Tag = cell;
        AttachPointer(cell, hit, onClick: () => Launch(cell, false));
        return cell;
    }

    private static readonly Brush DividerBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x8C, 0xFF, 0xFF, 0xFF)));

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    /// <summary>Clic (se c'è un'azione) e trascinamento per riordinare, comuni a icone e divisori.</summary>
    private void AttachPointer(Cell cell, UIElement hit, Action? onClick)
    {
        hit.MouseLeftButtonDown += (_, e) =>
        {
            _pressCell = cell;
            _pressPoint = e.GetPosition(this);
            hit.CaptureMouse();
            e.Handled = true;
        };
        hit.MouseMove += (_, e) =>
        {
            if (_pressCell != cell || e.LeftButton != MouseButtonState.Pressed) return;
            if ((e.GetPosition(this) - _pressPoint).Length < 6) return;
            hit.ReleaseMouseCapture();
            _pressCell = null;
            StartInternalDrag(cell);
        };
        hit.MouseLeftButtonUp += (_, e) =>
        {
            bool click = _pressCell == cell;
            _pressCell = null;
            hit.ReleaseMouseCapture();
            if (click) onClick?.Invoke();
            e.Handled = true;
        };
    }

    private Cell CreateDividerCell(DockItem item)
    {
        bool horiz = IsHorizontal;
        var line = new Border
        {
            Background = DividerBrush,
            Width = horiz ? 1.5 : BaseSize * 0.72,
            Height = horiz ? BaseSize * 0.72 : 1.5,
            CornerRadius = new CornerRadius(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var hit = new Border
        {
            Background = HitBrush,
            Child = line,
            HorizontalAlignment = horiz ? HorizontalAlignment.Stretch : EdgeHA,
            VerticalAlignment = horiz ? EdgeVA : VerticalAlignment.Stretch,
            Width = horiz ? double.NaN : ShelfThickness,
            Height = horiz ? ShelfThickness : double.NaN
        };

        var root = new Grid();
        root.Children.Add(hit);
        var cell = new Cell { Item = item, Root = root, BaseLength = DividerLength };
        root.Tag = cell;
        AttachPointer(cell, hit, onClick: null);
        return cell;
    }

    private void ComputeBaseCenters()
    {
        double pos = ContentStart(BaseTotal);
        foreach (var c in _cells)
        {
            c.BaseCenter = pos + c.BaseLength / 2;
            pos += c.BaseLength;
        }
    }

    private static double CurrentLength(Cell c, double baseSize) =>
        c.Item.Kind == DockItemKind.App ? baseSize * c.Scale + Spacing : c.BaseLength;

    /// <summary>Applica le dimensioni correnti e, se serve, sposta la dock così che l'icona sotto al cursore resti ferma.</summary>
    private void UpdateCellSizes(double? cursorAlong)
    {
        bool horiz = IsHorizontal;
        foreach (var c in _cells)
        {
            double len = CurrentLength(c, BaseSize);
            if (c.Hit != null && c.Item.Kind == DockItemKind.App)
                c.Hit.Width = c.Hit.Height = BaseSize * c.Scale;
            if (horiz) { c.Root.Width = len; c.Root.Height = ItemThickness; }
            else { c.Root.Height = len; c.Root.Width = ItemThickness; }
        }

        double offset = 0;
        if (cursorAlong is double a && _cells.Any(c => c.Scale != 1))
        {
            double total = 2 * Pad + _cells.Sum(c => CurrentLength(c, BaseSize));
            offset = a - MapAlong(a, total);
            if (!Overflow)
            {
                double limit = Math.Max(0, (WindowLength - total) / 2);
                offset = Math.Clamp(offset, -limit, limit);
            }
        }
        _alongOffset = offset;
        // Senza scorrimento si sposta tutta la dock; con lo scorrimento si sposta solo il contenuto ritagliato
        double dockShift = Overflow ? 0 : offset;
        double contentShift = Overflow ? offset - _scroll : 0;
        if (horiz) { SlideTransform.X = dockShift; _scrollTransform.X = contentShift; _scrollTransform.Y = 0; }
        else { SlideTransform.Y = dockShift; _scrollTransform.Y = contentShift; _scrollTransform.X = 0; }

        // La trasformazione si applica subito, il layout no: senza questo le posizioni lette
        // nello stesso frame (etichetta, hit test) mescolerebbero dimensioni vecchie e offset nuovo.
        DockRoot.UpdateLayout();
    }

    /// <summary>Converte una coordinata del layout "a riposo" nella posizione equivalente del layout ingrandito.</summary>
    private double MapAlong(double a, double newTotal)
    {
        double bs = ContentStart(BaseTotal);
        double ns = ContentStart(newTotal);
        if (a <= bs) return ns + (a - bs);
        foreach (var c in _cells)
        {
            double bl = c.BaseLength, nl = CurrentLength(c, BaseSize);
            if (a < bs + bl) return ns + (a - bs) / bl * nl;
            bs += bl;
            ns += nl;
        }
        return ns + (a - bs);
    }

    // ------------------------------------------------------------------ ciclo principale

    private void OnTick(object? sender, EventArgs e)
    {
        bool leftDown = (Native.GetAsyncKeyState(Native.VK_LBUTTON) & 0x8000) != 0;
        UpdateFullscreenState();
        if (!_windowVisible)
        {
            SetTimerInterval(leftDown ? 30 : 120);
            return;
        }

        Point c = CursorInWindow();

        // Un drag esterno può terminare senza DragLeave (es. rilascio su un'area trasparente)
        if (_externalDragOver && (!IsInsideDock(c, 24) || !leftDown))
        {
            _externalDragOver = false;
            RemovePlaceholder();
        }

        bool busy = _openMenus > 0 || _internalDrag || _externalDragOver || _edgeDragging || _removing.Count > 0;

        if (_config.AutoHide)
        {
            if (_shown)
            {
                if (busy || IsInsideDock(c, 12) || IsInHotZone(c))
                    _outsideSince = DateTime.MaxValue;
                else if (_outsideSince == DateTime.MaxValue)
                    _outsideSince = DateTime.Now;
                else if ((DateTime.Now - _outsideSince).TotalMilliseconds > HideDelayMs)
                    SetShown(false, true);
            }
            else
            {
                if (IsInHotZone(c))
                {
                    if (_hotSince == DateTime.MaxValue) _hotSince = DateTime.Now;
                    else if ((DateTime.Now - _hotSince).TotalMilliseconds > ShowDelayMs) SetShown(true, true);
                }
                else _hotSince = DateTime.MaxValue;
            }
        }

        UpdateScroll(c, busy);
        UpdateMagnification(c, busy);
        UpdateLabel(c, busy);
        UpdatePreview(busy);

        // 60 fps solo quando c'è qualcosa da animare; a riposo bastano 25 controlli al secondo
        bool animating = busy || IsInsideDock(c, 40) || Math.Abs(_scrollTarget - _scroll) >= 0.3 ||
                         _cells.Any(x => x.Scale != 1);
        SetTimerInterval(animating ? 16 : 40);
    }

    private void SetTimerInterval(int ms)
    {
        // Cambiare l'intervallo riavvia il timer: lo si fa solo quando serve davvero
        if ((int)_timer.Interval.TotalMilliseconds != ms) _timer.Interval = TimeSpan.FromMilliseconds(ms);
    }

    // ------------------------------------------------------------------ anteprima del gioco

    private const int PreviewDelayMs = 1000;

    private GamePreviewWindow? _preview;
    private Cell? _hoverCell, _previewCell, _noPreviewCell;
    private DateTime _hoverSince;
    private double _hoverCenter;
    private int _previewToken;
    private bool _previewShown;

    /// <summary>
    /// Dopo un secondo fermi sullo stesso gioco mostra l'anteprima. I dati iniziano a caricarsi subito,
    /// così di solito sono pronti allo scadere del secondo.
    /// </summary>
    private void UpdatePreview(bool busy)
    {
        var cell = _labelCell;
        if (cell != _noPreviewCell) _noPreviewCell = null;
        if (!_config.GamePreview || busy || cell == null || cell.Item.Kind != DockItemKind.App || cell == _noPreviewCell)
        {
            _hoverCell = null;
            HidePreview();
            return;
        }

        if (cell != _hoverCell)
        {
            _hoverCell = cell;
            _hoverSince = DateTime.Now;
            HidePreview();
            _ = GameInfoService.GetAsync(cell.Item); // precarica
            return;
        }

        if (_previewCell == cell || (DateTime.Now - _hoverSince).TotalMilliseconds < PreviewDelayMs) return;
        _previewCell = cell;
        _ = ShowPreviewAsync(cell, ++_previewToken);
    }

    private async Task ShowPreviewAsync(Cell cell, int token)
    {
        var info = await GameInfoService.GetAsync(cell.Item);
        if (info == null || token != _previewToken || _hoverCell != cell || !_shown) return;

        _preview ??= new GamePreviewWindow();
        double reach = EdgeGap + ItemThickness + 8;
        double anchor = (IsHorizontal ? Left : Top) + _hoverCenter;
        _preview.ShowFor(info, _config.Edge, DockWorkArea, reach, anchor);
        _previewShown = true;
        NameLabel.Visibility = Visibility.Collapsed;

        // La dock resta sopra l'anteprima
        Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
            Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
    }

    private void HidePreview()
    {
        _previewToken++;
        _previewCell = null;
        if (!_previewShown) return;
        _previewShown = false;
        _preview?.FadeOut();
    }

    private void UpdateMagnification(Point c, bool busy)
    {
        double maxS = _config.Magnification ? MaxScale : 1;
        bool active = _shown && !busy && maxS > 1 && IsInsideDock(c, 0);
        double a = Along(c);
        double range = BaseSize * 2.6;
        bool changed = false;

        foreach (var cell in _cells)
        {
            if (cell.Item.Kind != DockItemKind.App) continue;
            double target = 1;
            if (active)
            {
                double d = Math.Abs(a - cell.BaseCenter);
                if (d < range) target = 1 + (maxS - 1) * (Math.Cos(Math.PI * d / range) + 1) / 2;
            }
            double s = cell.Scale + (target - cell.Scale) * 0.35;
            if (Math.Abs(target - s) < 0.003) s = target;
            if (s != cell.Scale) { cell.Scale = s; changed = true; }
        }

        if (changed) UpdateCellSizes(a);
    }

    // ------------------------------------------------------------------ etichetta col nome

    /// <summary>
    /// Posizione calcolata con lo stesso modello che dimensiona e sposta le icone (non dal layout WPF,
    /// che è in ritardo di un frame durante l'ingrandimento): l'etichetta resta sempre allineata all'icona.
    /// </summary>
    private void UpdateLabel(Point c, bool busy)
    {
        Cell? hovered = null;
        double center = 0, iconSize = 0;
        double perp = EdgeDistance(c);

        if (_shown && !busy && perp >= -1 && perp <= EdgeGap + ItemThickness)
        {
            double total = 2 * Pad + _cells.Sum(x => CurrentLength(x, BaseSize));
            double pos = ContentStart(total) + _alongOffset;
            double a = Along(c);
            foreach (var cell in _cells)
            {
                double len = CurrentLength(cell, BaseSize);
                if (a >= pos && a < pos + len)
                {
                    if (cell.Item.Kind == DockItemKind.App)
                    {
                        hovered = cell;
                        center = pos + len / 2;
                        iconSize = BaseSize * cell.Scale;
                    }
                    break;
                }
                pos += len;
            }
        }

        if (hovered == null)
        {
            HideLabel();
            return;
        }

        if (hovered != _labelCell)
        {
            NameText.Text = hovered.Item.Name;
            NameLabel.Visibility = Visibility.Visible;
            if (_labelCell == null)
                NameLabel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)));
            _labelCell = hovered;
        }
        _hoverCenter = center;
        // Con l'anteprima aperta il titolo è già mostrato lì
        var labelVisibility = _previewShown ? Visibility.Collapsed : Visibility.Visible;
        if (NameLabel.Visibility != labelVisibility) NameLabel.Visibility = labelVisibility;

        NameLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = NameLabel.DesiredSize;
        double fromEdge = EdgeGap + Pad + iconSize + 10; // distanza dal bordo al lato vicino dell'etichetta
        double x, y;
        switch (_config.Edge)
        {
            case DockEdge.Bottom: x = center - size.Width / 2; y = Height - fromEdge - size.Height; break;
            case DockEdge.Top: x = center - size.Width / 2; y = fromEdge; break;
            case DockEdge.Left: x = fromEdge; y = center - size.Height / 2; break;
            default: x = Width - fromEdge - size.Width; y = center - size.Height / 2; break;
        }
        x = Math.Round(Math.Clamp(x, 4, Math.Max(4, Width - size.Width - 4)));
        y = Math.Round(Math.Clamp(y, 0, Math.Max(0, Height - size.Height)));
        if (Math.Abs(LabelTransform.X - x) >= 1 || Math.Abs(LabelTransform.Y - y) >= 1)
        {
            LabelTransform.X = x;
            LabelTransform.Y = y;
        }
    }

    private void HideLabel()
    {
        if (_labelCell == null && NameLabel.Visibility != Visibility.Visible) return;
        _labelCell = null;
        NameLabel.BeginAnimation(OpacityProperty, null);
        NameLabel.Visibility = Visibility.Collapsed;
    }

    private void ScanGames()
    {
        var dialog = new GameScanDialog(_config.Items) { Owner = this };
        _openMenus++;
        try
        {
            if (dialog.ShowDialog() != true || dialog.Selected.Count == 0) return;
            AddGames(dialog.Selected, dialog.SeparateStores);
        }
        finally
        {
            _openMenus = Math.Max(0, _openMenus - 1);
        }
    }

    private void AddGames(List<FoundGame> games, bool separateStores)
    {
        if (games.Count == 0) return;
        var added = new List<DockItem>();
        foreach (var group in games.GroupBy(g => g.Store))
        {
            if (separateStores && _config.Items.Count > 0 && _config.Items[^1].Kind != DockItemKind.Divider)
                _config.Items.Add(DockItem.Divider());
            foreach (var game in group)
            {
                var item = game.ToDockItem();
                _config.Items.Add(item);
                added.Add(item);
            }
        }
        App.Log($"Aggiunti {games.Count} giochi dalla scansione");
        Save();
        RebuildCells();
        _ = ImproveIconsAsync(added, report: false);
    }

    /// <summary>Configurazione guidata: al primo avvio o dal menu. Le scelte vengono applicate alla fine.</summary>
    private void ShowOnboarding()
    {
        var wizard = new OnboardingWindow(_config);
        _openMenus++;
        try
        {
            wizard.ShowDialog();
            _config.Edge = wizard.Edge;
            _config.IconSize = wizard.IconSize;
            _config.AutoHide = wizard.AutoHide;
            _config.HideOnFullscreen = wizard.HideOnFullscreen;
            _config.Magnification = wizard.Magnification;
            _config.GamePreview = wizard.GamePreview;
            _config.Monitor = wizard.Monitor;
            _config.Language = wizard.ChosenLanguage;
            Loc.Language = wizard.ChosenLanguage;
            _config.OnboardingCompleted = true;
            try { Autostart.Set(wizard.StartWithWindows); } catch { }
            App.Log("Configurazione guidata completata");
            Save();
            ApplyLayout();
            AddGames(wizard.Games, wizard.SeparateStores);
            if (wizard.AutoAddGames != _config.AutoAddGames) _ = SetAutoAddGamesAsync(wizard.AutoAddGames);
            // Fa vedere subito dove si trova la dock appena configurata
            SetShown(true, true);
        }
        finally
        {
            _openMenus = Math.Max(0, _openMenus - 1);
        }
    }

    // ------------------------------------------------------------------ icone online

    /// <summary>
    /// Per gli elementi con icona piccola cerca su Steam l'icona ufficiale (≥128 px) o, in mancanza,
    /// la copertina. Le immagini scaricate vengono salvate e riusate anche offline.
    /// </summary>
    private async Task ImproveIconsAsync(List<DockItem> items, bool report)
    {
        int improved = 0, lowRes = 0;
        foreach (var item in items.Where(i => i.Kind == DockItemKind.App))
        {
            if (!OnlineIcons.IsLowRes(item)) continue;
            lowRes++;
            string? appId = await OnlineIcons.FindSteamAppIdAsync(item);
            if (appId == null) continue;
            string? path = await OnlineIcons.DownloadClientIconAsync(appId) ?? await OnlineIcons.DownloadCoverAsync(appId);
            if (path == null) continue;
            item.Icon = path;
            improved++;
            Save();
            RebuildCells();
        }

        App.Log($"Icone migliorate: {improved} su {lowRes} a bassa risoluzione");
        if (report)
        {
            string text = lowRes == 0
                ? Loc.Tr("Tutte le icone sono già ad alta risoluzione.", "All icons are already high resolution.")
                : Loc.Tr($"Icone aggiornate da Steam: {improved} su {lowRes} a bassa risoluzione.", $"Icons updated from Steam: {improved} of {lowRes} low-resolution icons.") +
                  (improved < lowRes ? Loc.Tr("\n\nPer le altre puoi usare clic destro → Icona → Scegli immagine…", "\n\nFor the others use right-click → Icon → Choose image…") : "");
            ShowInfo(text);
        }
    }

    private async Task SetOnlineIconAsync(DockItem item, bool cover)
    {
        string? appId = await OnlineIcons.FindSteamAppIdAsync(item);
        string? path = appId == null ? null
            : cover ? await OnlineIcons.DownloadCoverAsync(appId)
            : await OnlineIcons.DownloadClientIconAsync(appId, minSize: 0);
        if (path == null)
        {
            ShowInfo(appId == null
                ? Loc.Tr($"Non ho trovato \"{item.Name}\" su Steam.", $"Couldn't find \"{item.Name}\" on Steam.")
                : cover ? Loc.Tr("Steam non ha una copertina per questo gioco.", "Steam has no cover for this game.") : Loc.Tr("Steam non ha un'icona per questo gioco: prova con la copertina.", "Steam has no icon for this game: try the cover instead."));
            return;
        }
        item.Icon = path;
        Save();
        RebuildCells();
    }

    private void ChooseIconFile(DockItem item)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.Tr($"Icona per {item.Name}", $"Icon for {item.Name}"),
            Filter = Loc.Tr("Immagini e icone|*.png;*.jpg;*.jpeg;*.bmp;*.ico;*.exe|Tutti i file|*.*", "Images and icons|*.png;*.jpg;*.jpeg;*.bmp;*.ico;*.exe|All files|*.*")
        };
        _openMenus++;
        try
        {
            if (dialog.ShowDialog(this) != true) return;
            item.Icon = dialog.FileName;
            Save();
            RebuildCells();
        }
        finally
        {
            _openMenus = Math.Max(0, _openMenus - 1);
        }
    }

    private void ShowInfo(string text)
    {
        _openMenus++;
        try { MessageBox.Show(this, text, "GameDock", MessageBoxButton.OK, MessageBoxImage.Information); }
        finally { _openMenus = Math.Max(0, _openMenus - 1); }
    }

    private void SetLanguage(string language)
    {
        Loc.Language = language;
        _config.Language = language;
        Save();
        HidePreview();
        GameInfoService.Reset(); // descrizioni e generi vanno ricaricati nella nuova lingua
        ApplyLayout(); // aggiorna i testi visibili; menu e finestre si creano già nella nuova lingua
    }

    private void Rename(Cell cell)
    {
        string original = cell.Item.OriginalName ?? DockItem.FromPath(cell.Item.Path).Name;
        var dialog = new RenameDialog(cell.Item.Name, original) { Owner = this };
        _openMenus++;
        try
        {
            if (dialog.ShowDialog() != true) return;
            cell.Item.Name = string.IsNullOrWhiteSpace(dialog.Value) ? original : dialog.Value;
            Save();
            _labelCell = null; // forza l'aggiornamento del testo
        }
        finally
        {
            _openMenus = Math.Max(0, _openMenus - 1);
        }
    }

    // ------------------------------------------------------------------ visibilità

    /// <summary>
    /// true = l'app in primo piano occupa tutto lo schermo della dock (gioco, video, browser in F11),
    /// false = no, null = finestra nostra o nessuna finestra (mantieni lo stato).
    /// </summary>
    private bool? IsFullscreenAppInFront()
    {
        IntPtr fg = Native.GetForegroundWindow();
        if (fg == IntPtr.Zero) return null;
        Native.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == _pid) return null;

        if (ShellClasses.Contains(Native.ClassName(fg))) return false;
        if (!Native.GetWindowRect(fg, out var r)) return null;

        // Conta solo un'app a schermo intero sul monitor della dock
        IntPtr monitor = Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST);
        if (monitor != _monitorHandle) return false;

        var info = new Native.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<Native.MONITORINFO>() };
        if (!Native.GetMonitorInfo(monitor, ref info)) return null;
        var m = info.rcMonitor;
        return r.Left <= m.Left && r.Top <= m.Top && r.Right >= m.Right && r.Bottom >= m.Bottom;
    }

    private void UpdateFullscreenState()
    {
        bool hidden;
        if (!_config.HideOnFullscreen) hidden = false;
        else if (IsFullscreenAppInFront() is bool b) hidden = b;
        else return;

        if (hidden == _fullscreenHidden) return;
        _fullscreenHidden = hidden;
        SetWindowVisible(!hidden);
    }

    private void SetWindowVisible(bool visible)
    {
        if (visible)
        {
            SetShown(!_config.AutoHide, false);
            Show();
            Native.SetWindowPos(_hwnd, Native.HWND_TOPMOST, 0, 0, 0, 0,
                Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
        }
        else
        {
            HidePreview();
            Hide();
        }
        _windowVisible = visible;
    }

    private void SetShown(bool shown, bool animate)
    {
        _shown = shown;
        _outsideSince = DateTime.MaxValue;
        _hotSince = DateTime.MaxValue;

        double sign = _config.Edge is DockEdge.Bottom or DockEdge.Right ? 1 : -1;
        double target = shown ? 0 : sign * (ItemThickness + EdgeGap + 12);
        var slideProp = IsHorizontal ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        var alongProp = IsHorizontal ? TranslateTransform.XProperty : TranslateTransform.YProperty;

        SlideTransform.BeginAnimation(alongProp, null);
        if (!shown) { SlideTransform.SetValue(alongProp, 0.0); _alongOffset = 0; HideLabel(); HidePreview(); }

        if (animate)
        {
            SlideTransform.BeginAnimation(slideProp, new DoubleAnimation(target, TimeSpan.FromMilliseconds(260))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });
        }
        else
        {
            SlideTransform.BeginAnimation(slideProp, null);
            SlideTransform.SetValue(slideProp, target);
        }

        double indicator = !shown && _config.AutoHide ? 1 : 0;
        Indicator.BeginAnimation(OpacityProperty, animate
            ? new DoubleAnimation(indicator, TimeSpan.FromMilliseconds(200))
            : null);
        if (!animate) Indicator.Opacity = indicator;

    }

    // ------------------------------------------------------------------ avvio elementi

    private void Launch(Cell cell, bool asAdmin)
    {
        string path = cell.Item.Path;
        string? launch = cell.Item.Launch;
        if (string.IsNullOrEmpty(launch) && !File.Exists(path) && !Directory.Exists(path))
        {
            MessageBox.Show(Loc.Tr($"Elemento non trovato:\n{path}", $"Item not found:\n{path}"), "GameDock", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            ProcessStartInfo psi;
            if (!string.IsNullOrEmpty(launch))
            {
                // Giochi dei negozi: si avviano tramite il loro launcher (steam://, com.epicgames.launcher://, shell:AppsFolder\...)
                psi = launch.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)
                    ? new ProcessStartInfo("explorer.exe", launch)
                    : new ProcessStartInfo(launch) { UseShellExecute = true };
            }
            else
            {
                psi = new ProcessStartInfo(path) { UseShellExecute = true };
                string? dir = Path.GetDirectoryName(path);
                if (File.Exists(path) && !string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                if (asAdmin) psi.Verb = "runas";
            }
            Process.Start(psi);
            HidePreview();
            _noPreviewCell = cell; // niente anteprima finché il mouse resta sull'icona appena avviata
            Bounce(cell);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // UAC annullato dall'utente
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Tr($"Impossibile aprire \"{cell.Item.Name}\":\n{ex.Message}", $"Couldn't open \"{cell.Item.Name}\":\n{ex.Message}"), "GameDock",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Bounce(Cell cell)
    {
        if (cell.Bounce == null) return;
        double amp = BaseSize * 0.45 * (_config.Edge is DockEdge.Bottom or DockEdge.Right ? -1 : 1);
        var anim = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(900) };
        var up = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var down = new QuadraticEase { EasingMode = EasingMode.EaseIn };
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(amp, KeyTime.FromPercent(0.22), up));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0.44), down));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(amp * 0.45, KeyTime.FromPercent(0.62), up));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0.8), down));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(1)));
        var prop = IsHorizontal ? TranslateTransform.YProperty : TranslateTransform.XProperty;
        cell.Bounce.BeginAnimation(prop, anim);
    }

    // ------------------------------------------------------------------ spostamento sui lati

    private void Shelf_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _edgeDragging = true;
        _edgeDragStart = CursorScreen();
        Shelf.CaptureMouse();
        Mouse.OverrideCursor = Cursors.SizeAll;
        e.Handled = true;
    }

    private void Shelf_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_edgeDragging) return;
        var p = CursorScreen();
        if ((p - _edgeDragStart).Length < 40) return;

        // Il monitor sotto al cursore: trascinando la dock su un altro schermo ci si sposta sopra
        Native.GetCursorPos(out var px);
        var monitor = Monitors.At(px.X, px.Y) ?? Monitors.Find(_config.Monitor);
        var wa = WorkAreaOf(monitor);
        var distances = new (DockEdge edge, double d)[]
        {
            (DockEdge.Left, p.X - wa.Left), (DockEdge.Right, wa.Right - p.X),
            (DockEdge.Top, p.Y - wa.Top), (DockEdge.Bottom, wa.Bottom - p.Y)
        };
        var nearest = distances.MinBy(x => x.d).edge;
        bool monitorChanged = monitor.Handle != _monitorHandle;
        if (nearest != _config.Edge || monitorChanged)
        {
            _config.Edge = nearest;
            if (monitorChanged) _config.Monitor = monitor.IsPrimary ? null : monitor.DeviceName;
            ApplyLayout();
        }
    }

    private void EndEdgeDrag()
    {
        if (!_edgeDragging) return;
        _edgeDragging = false;
        Mouse.OverrideCursor = null;
        if (Shelf.IsMouseCaptured) Shelf.ReleaseMouseCapture();
        Save();
    }

    // ------------------------------------------------------------------ drag & drop

    private void StartInternalDrag(Cell cell)
    {
        _internalDrag = true;
        _droppedInside = false;
        _dragCell = cell;
        cell.Root.Visibility = Visibility.Collapsed;

        try
        {
            DragDrop.DoDragDrop(DockRoot, new DataObject("GameDock.Item", cell.Item.Path), DragDropEffects.Move);
        }
        finally
        {
            _internalDrag = false;
            RemovePlaceholder();
            // Trascinato fuori dalla dock = rimosso (come su macOS)
            if (!_droppedInside && !IsInsideDock(CursorInWindow(), 40))
            {
                ForgetItem(cell.Item);
                Save();
                var icon = cell.Item.Kind == DockItemKind.App ? IconHelper.GetIcon(cell.Item.IconSource) : null;
                PoofEffect.Show(CursorScreen(), icon, BaseSize);
            }
            _dragCell = null;
            RebuildCells();
        }
    }

    private void DockRoot_DragOver(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_internalDrag) e.Effects = DragDropEffects.Move;
        else if (e.Data.GetDataPresent(DataFormats.FileDrop) || LinkShortcuts.HasLink(e.Data))
            e.Effects = (e.AllowedEffects & DragDropEffects.Link) != 0 ? DragDropEffects.Link : DragDropEffects.Copy;
        else { e.Effects = DragDropEffects.None; return; }

        if (!_internalDrag) _externalDragOver = true;

        // Con la lista più lunga dello schermo, vicino alle estremità scorre da sola
        if (Overflow)
        {
            var p = e.GetPosition(DockRoot);
            double along = IsHorizontal ? p.X : p.Y;
            const double zone = 56, speed = 14;
            if (along < zone) _scrollTarget = Math.Max(MinScroll, _scrollTarget - speed);
            else if (along > MaxDockLength - zone) _scrollTarget = Math.Min(MaxScroll, _scrollTarget + speed);
        }

        ShowPlaceholder(ComputeInsertIndex(e.GetPosition(ItemsHost)));
    }

    private void DockRoot_DragLeave(object sender, DragEventArgs e)
    {
        // DragLeave scatta anche passando da un figlio all'altro: lo ignoriamo se siamo ancora sopra la dock
        var p = e.GetPosition(DockRoot);
        if (new Rect(DockRoot.RenderSize).Contains(p)) return;
        _externalDragOver = false;
        RemovePlaceholder();
    }

    private void DockRoot_Drop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        int index = _placeholderIndex >= 0 ? _placeholderIndex : ComputeInsertIndex(e.GetPosition(ItemsHost));
        RemovePlaceholder();
        _externalDragOver = false;

        if (_internalDrag && _dragCell != null)
        {
            _droppedInside = true;
            _config.Items.Remove(_dragCell.Item);
            _config.Items.Insert(Math.Clamp(index, 0, _config.Items.Count), _dragCell.Item);
            Save();
            return; // RebuildCells avviene al termine di DoDragDrop
        }

        string[]? paths = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (paths == null || paths.Length == 0)
        {
            // Link da browser o barra degli indirizzi: genera un collegamento .url
            string? url = LinkShortcuts.TryGetUrl(e.Data);
            if (url == null) return;
            try { paths = new[] { LinkShortcuts.CreateShortcut(e.Data, url) }; }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.Tr($"Impossibile creare il collegamento:\n{ex.Message}", $"Couldn't create the shortcut:\n{ex.Message}"), "GameDock",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
        }
        index = Math.Clamp(index, 0, _config.Items.Count);
        foreach (var path in paths)
        {
            if (_config.Items.Any(i => i.Kind == DockItemKind.App &&
                                       string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase)))
                continue;
            _config.Items.Insert(index++, DockItem.FromPath(path));
        }
        Save();
        RebuildCells();
    }

    /// <summary>Indice di inserimento nella lista degli elementi (escluso quello trascinato).</summary>
    private int ComputeInsertIndex(Point posInHost)
    {
        double a = IsHorizontal ? posInHost.X : posInHost.Y;
        int k = 0;
        foreach (var c in _cells)
        {
            if (c == _dragCell) continue;
            var pos = c.Root.TranslatePoint(new Point(0, 0), ItemsHost);
            double center = IsHorizontal ? pos.X + c.Root.ActualWidth / 2 : pos.Y + c.Root.ActualHeight / 2;
            if (a < center) return k;
            k++;
        }
        return k;
    }

    private void ShowPlaceholder(int index)
    {
        if (index == _placeholderIndex && _placeholder != null) return;
        RemovePlaceholder();

        int child = 0, count = 0;
        foreach (var c in _cells)
        {
            if (c != _dragCell)
            {
                if (count == index) break;
                count++;
            }
            child++;
        }

        double len = BaseSize + Spacing;
        _placeholder = new Border
        {
            Width = IsHorizontal ? len : ItemThickness,
            Height = IsHorizontal ? ItemThickness : len
        };
        ItemsHost.Children.Insert(child, _placeholder);
        _placeholderIndex = index;
    }

    private void RemovePlaceholder()
    {
        if (_placeholder != null) ItemsHost.Children.Remove(_placeholder);
        _placeholder = null;
        _placeholderIndex = -1;
    }

    // ------------------------------------------------------------------ menu contestuale

    private void DockRoot_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        Cell? cell = null;
        for (var d = e.OriginalSource as DependencyObject; d != null && d != DockRoot; d = VisualTreeHelper.GetParent(d))
        {
            if (d is FrameworkElement { Tag: Cell c }) { cell = c; break; }
        }

        var menu = new ContextMenu();
        if (cell?.Item.Kind == DockItemKind.App)
        {
            var c = cell;
            menu.Items.Add(Item(Loc.Tr("Apri", "Open"), () => Launch(c, false)));
            string ext = Path.GetExtension(c.Item.Path).ToLowerInvariant();
            if (string.IsNullOrEmpty(c.Item.Launch) && ext is ".exe" or ".lnk" or ".bat" or ".cmd" or ".msc")
                menu.Items.Add(Item(Loc.Tr("Esegui come amministratore", "Run as administrator"), () => Launch(c, true)));
            menu.Items.Add(Item(Loc.Tr("Rinomina…", "Rename…"), () => Rename(c)));
            var iconMenu = new MenuItem { Header = Loc.Tr("Icona", "Icon") };
            iconMenu.Items.Add(Item(Loc.Tr("Icona ufficiale da Steam", "Official icon from Steam"),() => _ = SetOnlineIconAsync(c.Item, cover: false)));
            iconMenu.Items.Add(Item(Loc.Tr("Copertina da Steam", "Cover from Steam"),() => _ = SetOnlineIconAsync(c.Item, cover: true)));
            iconMenu.Items.Add(Item(Loc.Tr("Scegli immagine…", "Choose image…"),() => ChooseIconFile(c.Item)));
            iconMenu.Items.Add(new Separator());
            iconMenu.Items.Add(Item(Loc.Tr("Ripristina icona originale", "Restore original icon"),() =>
            {
                c.Item.Icon = c.Item.DefaultIcon;
                Save();
                RebuildCells();
            }));
            menu.Items.Add(iconMenu);
            menu.Items.Add(Item(Loc.Tr("Mostra in Esplora file", "Show in File Explorer"),() => RevealInExplorer(c.Item.Path)));
            menu.Items.Add(new Separator());
            menu.Items.Add(Item(IsHorizontal ? Loc.Tr("Aggiungi divisore a sinistra", "Add divider on the left") : Loc.Tr("Aggiungi divisore sopra", "Add divider above"),
                () => InsertDivider(_config.Items.IndexOf(c.Item))));
            menu.Items.Add(Item(IsHorizontal ? Loc.Tr("Aggiungi divisore a destra", "Add divider on the right") : Loc.Tr("Aggiungi divisore sotto", "Add divider below"),
                () => InsertDivider(_config.Items.IndexOf(c.Item) + 1)));
            menu.Items.Add(Item(Loc.Tr("Rimuovi dalla Dock", "Remove from Dock"),() => RemoveItemAnimated(c)));
            if (GameUninstaller.Plan(c.Item) is { } plan)
                menu.Items.Add(Item(_uninstalling.Contains(c.Item)
                        ? Loc.Tr("Disinstallazione in corso…", "Uninstalling…")
                        : Loc.Tr("Disinstalla…", "Uninstall…"), () => Uninstall(c.Item, plan)));
            menu.Items.Add(new Separator());
        }
        else if (cell?.Item.Kind == DockItemKind.Divider)
        {
            var c = cell;
            menu.Items.Add(Item(Loc.Tr("Rimuovi divisore", "Remove divider"),() => RemoveItemAnimated(c)));
            menu.Items.Add(new Separator());
        }
        else
        {
            menu.Items.Add(Item(Loc.Tr("Aggiungi divisore", "Add divider"),() => InsertDivider(_config.Items.Count)));
            menu.Items.Add(new Separator());
        }

        menu.Items.Add(Item(Loc.Tr("Cerca giochi installati…", "Find installed games…"), ScanGames));
        menu.Items.Add(Item(Loc.Tr("Configurazione guidata…", "Setup wizard…"), ShowOnboarding));
        menu.Items.Add(Item(Loc.Tr("Migliora icone a bassa risoluzione", "Improve low-resolution icons"),() => _ = ImproveIconsAsync(_config.Items.ToList(), report: true)));
        menu.Items.Add(Item(Loc.Tr("Aggiungi automaticamente i nuovi giochi", "Automatically add new games"),
            () => _ = SetAutoAddGamesAsync(!_config.AutoAddGames), _config.AutoAddGames));
        menu.Items.Add(new Separator());

        var position = new MenuItem { Header = Loc.Tr("Posizione sullo schermo", "Screen position") };
        foreach (var (edge, label) in new[]
                 {
                     (DockEdge.Bottom, Loc.Tr("In basso", "Bottom")), (DockEdge.Top, Loc.Tr("In alto", "Top")),
                     (DockEdge.Left, Loc.Tr("A sinistra", "Left")), (DockEdge.Right, Loc.Tr("A destra", "Right"))
                 })
        {
            var e2 = edge;
            position.Items.Add(Item(label, () => { _config.Edge = e2; Save(); ApplyLayout(); }, _config.Edge == edge));
        }
        menu.Items.Add(position);

        var monitors = Monitors.All();
        if (monitors.Count > 1)
        {
            var screens = new MenuItem { Header = Loc.Tr("Schermo", "Display") };
            for (int i = 0; i < monitors.Count; i++)
            {
                var m = monitors[i];
                screens.Items.Add(Item(Monitors.Label(m, i), () => SetMonitor(m.IsPrimary ? null : m.DeviceName),
                    m.Handle == _monitorHandle));
            }
            menu.Items.Add(screens);
        }

        var sizes = new MenuItem { Header = Loc.Tr("Dimensione icone", "Icon size") };
        foreach (var (size, label) in new[] { (40.0, Loc.Tr("Piccole", "Small")), (52.0, Loc.Tr("Medie", "Medium")), (64.0, Loc.Tr("Grandi", "Large")), (80.0, Loc.Tr("Molto grandi", "Extra large")) })
        {
            var s2 = size;
            sizes.Items.Add(Item(label, () => { _config.IconSize = s2; Save(); ApplyLayout(); },
                Math.Abs(_config.IconSize - size) < 0.5));
        }
        menu.Items.Add(sizes);

        menu.Items.Add(Item(Loc.Tr("Ingrandimento al passaggio", "Magnify on hover"),() =>
        {
            _config.Magnification = !_config.Magnification; Save(); ApplyLayout();
        }, _config.Magnification));
        menu.Items.Add(Item(Loc.Tr("Nascondi automaticamente", "Auto-hide"),() =>
        {
            _config.AutoHide = !_config.AutoHide; Save(); SetShown(true, true);
        }, _config.AutoHide));
        menu.Items.Add(Item(Loc.Tr("Nascondi con app a schermo intero", "Hide with fullscreen apps"),() =>
        {
            _config.HideOnFullscreen = !_config.HideOnFullscreen; Save();
        }, _config.HideOnFullscreen));
        bool autostart = Autostart.IsEnabled;
        menu.Items.Add(Item(Loc.Tr("Avvia con Windows", "Start with Windows"),() =>
        {
            try { Autostart.Set(!autostart); } catch { }
        }, autostart));
        menu.Items.Add(Item(Loc.Tr("Anteprima del gioco al passaggio", "Game preview on hover"), () =>
        {
            _config.GamePreview = !_config.GamePreview; Save();
            if (!_config.GamePreview) HidePreview();
        }, _config.GamePreview));

        var language = new MenuItem { Header = "Lingua / Language" };
        foreach (var (code, label) in new[] { (Loc.Italian, "Italiano"), (Loc.English, "English") })
        {
            var lang = code;
            language.Items.Add(Item(label, () => SetLanguage(lang), Loc.Language == code));
        }
        menu.Items.Add(language);
        menu.Items.Add(new Separator());
        menu.Items.Add(Item(Loc.Tr("Cerca aggiornamenti…", "Check for updates…"), () => _ = CheckUpdatesAsync(manual: true)));
        menu.Items.Add(Item(Loc.Tr("Controlla aggiornamenti automaticamente", "Check for updates automatically"), () =>
        {
            _config.CheckForUpdates = !_config.CheckForUpdates; Save();
        }, _config.CheckForUpdates));
        menu.Items.Add(Item(Loc.Tr($"Esci da GameDock {Updater.Current}", $"Quit GameDock {Updater.Current}"),() =>
        {
            App.Log("Uscita dal menu");
            _exiting = true;
            Close();
            Application.Current.Shutdown();
        }));

        menu.Opened += (_, _) => _openMenus++;
        menu.Closed += (_, _) => _openMenus = Math.Max(0, _openMenus - 1);
        menu.PlacementTarget = DockRoot;
        menu.Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint;
        Activate();
        menu.IsOpen = true;
    }

    private static MenuItem Item(string header, Action action, bool? isChecked = null)
    {
        var item = new MenuItem { Header = header };
        if (isChecked.HasValue) item.IsChecked = isChecked.Value;
        item.Click += (_, _) => action();
        return item;
    }

    private void InsertDivider(int index)
    {
        _config.Items.Insert(Math.Clamp(index, 0, _config.Items.Count), DockItem.Divider());
        Save();
        RebuildCells();
    }

    // ------------------------------------------------------------------ disinstallazione

    private readonly HashSet<DockItem> _uninstalling = new();

    /// <summary>
    /// Chiede conferma, avvia la disinstallazione e controlla ogni pochi secondi (per al massimo un'ora) se il gioco
    /// è stato rimosso: in quel caso l'icona sparisce dalla dock. Non finisce tra i giochi ignorati, così se viene
    /// reinstallato l'aggiunta automatica lo rimette.
    /// </summary>
    private void Uninstall(DockItem item, UninstallPlan plan)
    {
        _openMenus++;
        MessageBoxResult answer;
        try
        {
            answer = MessageBox.Show(this,
                Loc.Tr($"Vuoi disinstallare \"{item.Name}\" dal PC?\n\n{plan.Description}\nQuando sarà stato rimosso, l'icona sparirà dalla dock.",
                       $"Do you want to uninstall \"{item.Name}\" from this PC?\n\n{plan.Description}\nOnce it's removed, its icon will disappear from the dock."),
                "GameDock", MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        }
        finally { _openMenus = Math.Max(0, _openMenus - 1); }
        if (answer != MessageBoxResult.OK) return;

        try { plan.Start(); }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { return; } // UAC annullato
        catch (Exception ex)
        {
            App.Log($"Disinstallazione di {item.Name}: {ex.Message}");
            ShowInfo(Loc.Tr($"Impossibile avviare la disinstallazione:\n{ex.Message}", $"Couldn't start the uninstall:\n{ex.Message}"));
            return;
        }
        App.Log($"Disinstallazione avviata: {item.Name}");
        if (!_uninstalling.Add(item)) return;

        DateTime until = DateTime.Now.AddHours(1);
        var watch = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        bool busy = false;
        watch.Tick += async (_, _) =>
        {
            if (busy) return;
            busy = true;
            bool gone;
            try { gone = await Task.Run(plan.IsGone); }
            catch { gone = false; }
            busy = false;

            if (!gone && DateTime.Now < until && _config.Items.Contains(item)) return;
            watch.Stop();
            _uninstalling.Remove(item);
            if (!gone || !_config.Items.Contains(item)) return;

            App.Log($"Gioco disinstallato, tolto dalla dock: {item.Name}");
            if (_cells.FirstOrDefault(c => c.Item == item) is { } cell) RemoveItemAnimated(cell, forget: false);
            else { _config.Items.Remove(item); Save(); RebuildCells(); }
        };
        watch.Start();
    }

    /// <summary>L'icona si rimpicciolisce e svanisce mentre lo spazio che occupava si richiude.</summary>
    private void RemoveItemAnimated(Cell cell, bool forget = true)
    {
        if (!_removing.Add(cell)) return;

        var shrinkTarget = cell.Hit?.Child as UIElement ?? cell.Root.Children[0];
        var scale = new ScaleTransform(1, 1);
        shrinkTarget.RenderTransformOrigin = new Point(0.5, 0.5);
        shrinkTarget.RenderTransform = scale;
        var shrink = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(240))
        {
            EasingFunction = new BackEase { EasingMode = EasingMode.EaseIn, Amplitude = 0.4 }
        };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, shrink);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, shrink);
        cell.Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(240)));

        var lengthProp = IsHorizontal ? WidthProperty : HeightProperty;
        double from = IsHorizontal ? cell.Root.ActualWidth : cell.Root.ActualHeight;
        var collapse = new DoubleAnimation(from, 0, TimeSpan.FromMilliseconds(260))
        {
            BeginTime = TimeSpan.FromMilliseconds(120),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
        };
        collapse.Completed += (_, _) =>
        {
            _removing.Remove(cell);
            if (forget) ForgetItem(cell.Item);
            else _config.Items.Remove(cell.Item);
            Save();
            RebuildCells();
        };
        cell.Root.BeginAnimation(lengthProp, collapse);
    }

    private static void RevealInExplorer(string path)
    {
        try { Process.Start("explorer.exe", $"/select,\"{path}\""); } catch { }
    }
}
