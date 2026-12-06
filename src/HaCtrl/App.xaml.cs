using HaCtrl.Platform;
using Microsoft.UI.Xaml;

namespace HaCtrl;

public partial class App : Application
{
    private SingleInstanceGuard? _singleInstance;
    private MainWindow? _window;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnAppUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _singleInstance = new SingleInstanceGuard();
        if (!_singleInstance.IsPrimaryInstance)
        {
            _singleInstance.NotifyExistingInstance();
            _singleInstance.Dispose();
            Environment.Exit(0);
            return;
        }

        string[] cmdArgs = Environment.GetCommandLineArgs();
        bool forceShow = cmdArgs.Any(a => string.Equals(a, "--show", StringComparison.OrdinalIgnoreCase));

        _window = new MainWindow(_singleInstance, forceShow);
    }

    private void OnAppUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        try
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "HA Ctrl",
                "v2");
            Directory.CreateDirectory(dir);
            File.AppendAllText(
                Path.Combine(dir, "crash.log"),
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {e.Message}\n{e.Exception}\n\n");
        }
        catch
        {
            // Ignore logging error.
        }
    }
}
