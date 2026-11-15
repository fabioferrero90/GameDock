using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace GameDock;

/// <summary>Scansiona i negozi e lascia scegliere quali giochi aggiungere alla dock.</summary>
internal sealed class GameScanDialog : Window
{
    private sealed class Row
    {
        public required FoundGame Game;
        public required CheckBox Check;
        public required Image Icon;
        public bool AlreadyInDock;
    }

    private static readonly Dictionary<string, string> StoreColors = new()
    {
        [GameScanner.Steam] = "#FF1B6FA8",
        [GameScanner.Epic] = "#FF4A4A52",
        [GameScanner.Gog] = "#FF86328A",
        [GameScanner.Xbox] = "#FF107C10",
        [GameScanner.Hydra] = "#FF0F8A80"
    };

    private readonly IReadOnlyList<DockItem> _existing;
    private readonly List<Row> _rows = new();
    private readonly StackPanel _list = new();
    private readonly TextBlock _status;
    private readonly Button _add;
    private readonly CheckBox _separate;
    private readonly Style _checkStyle = CheckStyle();

    /// <summary>Giochi scelti, nell'ordine in cui vanno aggiunti.</summary>
    public List<FoundGame> Selected { get; } = new();
    public bool SeparateStores => _separate.IsChecked == true;

    public GameScanDialog(IReadOnlyList<DockItem> existing)
    {
        _existing = existing;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        Topmost = true;
        Title = Loc.Tr("Cerca giochi installati", "Find installed games");
        Icon = App.AppIcon;
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var title = new TextBlock
        {
            Text = Loc.Tr("Giochi installati", "Installed games"),
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.White
        };
        _status = new TextBlock
        {
            Text = Loc.Tr("Ricerca in Steam, Epic Games, GOG, Xbox e Hydra…", "Searching Steam, Epic Games, GOG, Xbox and Hydra…"),
            FontSize = 12.5,
            Foreground = Brush("#99FFFFFF"),
            Margin = new Thickness(0, 4, 0, 12)
        };

        var scroll = new ScrollViewer
        {
            Content = _list,
            Width = 500,
            Height = 420,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brush("#FF242428"),
            Padding = new Thickness(6)
        };
        var listBorder = new Border
        {
            Child = scroll,
            CornerRadius = new CornerRadius(8),
            BorderBrush = Brush("#33FFFFFF"),
            BorderThickness = new Thickness(1),
            ClipToBounds = true
        };

        var all = new Button { Content = Loc.Tr("Seleziona tutti", "Select all"),Style = RenameDialog.ButtonStyle("#FF3A3A40"), Margin = new Thickness(0, 0, 8, 0) };
        var none = new Button { Content = Loc.Tr("Nessuno", "None"),Style = RenameDialog.ButtonStyle("#FF3A3A40") };
        all.Click += (_, _) => SetAll(true);
        none.Click += (_, _) => SetAll(false);

        _separate = new CheckBox
        {
            Content = Loc.Tr("Separa i negozi con divisori", "Separate stores with dividers"),
            IsChecked = true,
            Style = _checkStyle,
            Margin = new Thickness(0, 12, 0, 0)
        };

        var cancel = new Button { Content = Loc.Tr("Annulla", "Cancel"),Style = RenameDialog.ButtonStyle("#FF3A3A40"), IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
        _add = new Button { Content = Loc.Tr("Aggiungi", "Add"),Style = RenameDialog.ButtonStyle("#FF0A84FF"), IsDefault = true, IsEnabled = false };
        _add.Click += (_, _) =>
        {
            Selected.AddRange(_rows.Where(r => r.Check.IsChecked == true && !r.AlreadyInDock).Select(r => r.Game));
            DialogResult = Selected.Count > 0;
        };

        var selectionButtons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        selectionButtons.Children.Add(all);
        selectionButtons.Children.Add(none);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        actions.Children.Add(cancel);
        actions.Children.Add(_add);

        var panel = new StackPanel();
        panel.Children.Add(title);
        panel.Children.Add(_status);
        panel.Children.Add(listBorder);
        panel.Children.Add(selectionButtons);
        panel.Children.Add(_separate);
        panel.Children.Add(actions);

        var root = new Border
        {
            Child = panel,
            Padding = new Thickness(20),
            Margin = new Thickness(16),
            CornerRadius = new CornerRadius(12),
            Background = Brush("#F51E1E22"),
            BorderBrush = Brush("#40FFFFFF"),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 2, Opacity = 0.5, Color = Colors.Black }
        };
        root.MouseLeftButtonDown += (_, e) =>
        {
            if (e.OriginalSource is Border or StackPanel or TextBlock { Parent: StackPanel }) DragMove();
        };
        Content = root;

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { DialogResult = false; e.Handled = true; }
        };
        Loaded += async (_, _) =>
        {
            Activate();
            var games = await Task.Run(GameScanner.ScanAll);
            Populate(games);
        };
    }

    private void Populate(List<FoundGame> games)
    {
        _list.Children.Clear();
        if (games.Count == 0)
        {
            _status.Text = Loc.Tr("Nessun gioco trovato.", "No games found.");
            return;
        }

        foreach (var group in games.GroupBy(g => g.Store))
        {
            _list.Children.Add(new TextBlock
            {
                Text = group.Key,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brush("#B3FFFFFF"),
                Margin = new Thickness(8, _list.Children.Count == 0 ? 4 : 14, 0, 4)
            });
            foreach (var game in group) _list.Children.Add(CreateRow(game));
        }

        int newCount = _rows.Count(r => !r.AlreadyInDock);
        _status.Text = Loc.Tr($"Trovati {games.Count} giochi", $"Found {games.Count} games") +
                       (newCount < games.Count ? Loc.Tr($", {games.Count - newCount} già nella dock", $", {games.Count - newCount} already in the dock") : "") + ".";
        UpdateAddButton();

        // Icone caricate dopo aver mostrato la lista, una alla volta, per non bloccare la finestra
        foreach (var row in _rows)
        {
            var r = row;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
                r.Icon.Source = IconHelper.GetIcon(r.Game.Icon ?? r.Game.Exe ?? r.Game.InstallDir));
        }
        _ = LoadSteamIconsAsync();
    }

    /// <summary>
    /// Per i giochi con icona locale piccola scarica quella di Steam (o la copertina) e la mostra subito;
    /// la stessa immagine viene poi usata quando il gioco è aggiunto alla dock.
    /// </summary>
    private async Task LoadSteamIconsAsync()
    {
        foreach (var row in _rows.ToList())
        {
            if (!IsLoaded) return; // finestra chiusa
            var item = row.Game.ToDockItem();
            if (!OnlineIcons.IsLowRes(item)) continue;

            string? appId = await OnlineIcons.FindSteamAppIdAsync(item);
            if (appId == null) continue;
            string? path = await OnlineIcons.DownloadClientIconAsync(appId) ?? await OnlineIcons.DownloadCoverAsync(appId);
            if (path == null || !IsLoaded) continue;

            row.Game.Icon = path;
            row.Icon.Source = IconHelper.GetIcon(path);
        }
    }

    private FrameworkElement CreateRow(FoundGame game)
    {
        bool already = IsInDock(game);
        var check = new CheckBox
        {
            IsChecked = !already,
            IsEnabled = !already,
            Style = _checkStyle,
            VerticalAlignment = VerticalAlignment.Center
        };
        var icon = new Image { Width = 30, Height = 30, Margin = new Thickness(10, 0, 10, 0) };
        RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
        icon.Clip = new RectangleGeometry(new Rect(0, 0, 30, 30), 30 * MainWindow.IconCornerRatio, 30 * MainWindow.IconCornerRatio);

        var name = new TextBlock
        {
            Text = game.Name,
            FontSize = 13.5,
            Foreground = already ? Brush("#80FFFFFF") : Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var badge = new Border
        {
            Background = Brush(StoreColors.GetValueOrDefault(game.Store, "#FF3A3A40")),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(8, 1, 8, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Child = new TextBlock
            {
                Text = already ? Loc.Tr("Già nella dock", "Already in dock") : game.Store,
                FontSize = 11,
                Foreground = Brushes.White
            }
        };
        if (already) badge.Background = Brush("#FF3A3A40");

        var grid = new Grid { Margin = new Thickness(4, 2, 4, 2) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(icon, 1);
        Grid.SetColumn(name, 2);
        Grid.SetColumn(badge, 3);
        grid.Children.Add(check);
        grid.Children.Add(icon);
        grid.Children.Add(name);
        grid.Children.Add(badge);

        var row = new Border
        {
            Child = grid,
            Padding = new Thickness(6, 5, 6, 5),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            Cursor = already ? Cursors.Arrow : Cursors.Hand
        };
        if (!already)
        {
            row.MouseEnter += (_, _) => row.Background = Brush("#14FFFFFF");
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, e) =>
            {
                if (e.OriginalSource is DependencyObject d && IsInside(d, check)) return;
                check.IsChecked = check.IsChecked != true;
            };
        }
        check.Checked += (_, _) => UpdateAddButton();
        check.Unchecked += (_, _) => UpdateAddButton();

        _rows.Add(new Row { Game = game, Check = check, Icon = icon, AlreadyInDock = already });
        return row;
    }

    private static bool IsInside(DependencyObject d, DependencyObject ancestor)
    {
        for (var x = d; x != null; x = VisualTreeHelper.GetParent(x))
            if (x == ancestor) return true;
        return false;
    }

    /// <summary>Gioco già in dock: stesso URI di avvio, oppure un elemento che punta dentro la sua cartella.</summary>
    private bool IsInDock(FoundGame game)
    {
        string dir = game.InstallDir.TrimEnd('\\') + "\\";
        return _existing.Any(i => i.Kind == DockItemKind.App &&
            ((!string.IsNullOrEmpty(i.Launch) && string.Equals(i.Launch, game.Launch, StringComparison.OrdinalIgnoreCase)) ||
             (!string.IsNullOrEmpty(i.Path) && i.Path.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) ||
             (game.Exe != null && string.Equals(i.Path, game.Exe, StringComparison.OrdinalIgnoreCase)) ||
             LinkMatches(i.Path, dir, game.Launch)));
    }

    /// <summary>
    /// Collegamento .lnk che punta a un eseguibile nella cartella del gioco, oppure a un launcher
    /// con l'URI del gioco negli argomenti (es. i collegamenti creati da Hydra).
    /// </summary>
    private static bool LinkMatches(string path, string dir, string? launch)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return false;
        try
        {
            var shell = Type.GetTypeFromProgID("WScript.Shell");
            if (shell == null) return false;
            dynamic ws = Activator.CreateInstance(shell)!;
            dynamic link = ws.CreateShortcut(path);
            string target = link.TargetPath, args = link.Arguments;
            return target.StartsWith(dir, StringComparison.OrdinalIgnoreCase) ||
                   (!string.IsNullOrEmpty(launch) && args.Contains(launch, StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }

    private void SetAll(bool value)
    {
        foreach (var r in _rows.Where(r => !r.AlreadyInDock)) r.Check.IsChecked = value;
    }

    private void UpdateAddButton()
    {
        int n = _rows.Count(r => r.Check.IsChecked == true && !r.AlreadyInDock);
        _add.IsEnabled = n > 0;
        _add.Content = n > 0 ? Loc.Tr($"Aggiungi ({n})", $"Add ({n})") : Loc.Tr("Aggiungi", "Add");
        _add.Opacity = n > 0 ? 1 : 0.5;
    }

    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    internal static Style CheckStyle() => (Style)XamlReader.Parse(@"
<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
       xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='CheckBox'>
  <Setter Property='Foreground' Value='White' />
  <Setter Property='FontSize' Value='13' />
  <Setter Property='Cursor' Value='Hand' />
  <Setter Property='Template'>
    <Setter.Value>
      <ControlTemplate TargetType='CheckBox'>
        <StackPanel Orientation='Horizontal' Background='Transparent'>
          <Border x:Name='Box' Width='18' Height='18' CornerRadius='5' BorderThickness='1.5'
                  BorderBrush='#80FFFFFF' Background='Transparent' VerticalAlignment='Center'>
            <Path x:Name='Mark' Data='M 3.5 9 L 7.5 13 L 14.5 5' Stroke='White' StrokeThickness='2'
                  StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Visibility='Collapsed' />
          </Border>
          <ContentPresenter Margin='8,0,0,0' VerticalAlignment='Center' />
        </StackPanel>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
            <Setter TargetName='Box' Property='Background' Value='#FF0A84FF' />
            <Setter TargetName='Box' Property='BorderBrush' Value='#FF0A84FF' />
            <Setter TargetName='Mark' Property='Visibility' Value='Visible' />
          </Trigger>
          <Trigger Property='IsEnabled' Value='False'>
            <Setter Property='Opacity' Value='0.35' />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>");
}
