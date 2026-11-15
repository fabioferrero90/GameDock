using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameDock;

public partial class App : Application
{
    private Mutex? _mutex;

    /// <summary>Icona dell'app per le finestre (barra delle applicazioni, Alt+Tab).</summary>
    public static ImageSource AppIcon { get; } = BitmapFrame.Create(IconUri);

    /// <summary>L'immagine più grande contenuta nell'icona (BitmapFrame.Create prenderebbe la più piccola).</summary>
    public static ImageSource AppIconLarge { get; } =
        new IconBitmapDecoder(IconUri, BitmapCreateOptions.None, BitmapCacheOption.OnLoad)
            .Frames.OrderByDescending(f => f.PixelWidth).First();

    private static Uri IconUri => new("pack://application:,,,/GameDock;component/Assets/GameDock.ico", UriKind.Absolute);

    public static string VersionText =>
        typeof(App).Assembly.GetName().Version is { } v ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.0.0";

    /// <summary>Registro di avvii, chiusure ed errori in %AppData%\GameDock\gamedock.log.</summary>
    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(ConfigStore.Folder);
            string path = Path.Combine(ConfigStore.Folder, "gamedock.log");
            if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                File.Delete(path);
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}\n");
        }
        catch { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, "GameDock_SingleInstance", out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        Log($"Avvio (pid {Environment.ProcessId}, {Environment.ProcessPath})");

        DispatcherUnhandledException += (_, args) =>
        {
            Log($"Errore gestito: {args.Exception}");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log($"Errore fatale: {args.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log($"Errore in un task: {args.Exception}");
            args.SetObserved();
        };
        SessionEnding += (_, args) => Log($"Fine sessione Windows ({args.ReasonSessionEnding})");

        var config = ConfigStore.Load();
        Loc.Language = Loc.Normalize(config.Language);
        var window = new MainWindow(config);
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log($"Chiusura (codice {e.ApplicationExitCode})");
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
