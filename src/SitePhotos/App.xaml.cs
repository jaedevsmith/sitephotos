using System.Windows;
using System.Windows.Threading;
using SitePhotos.Data;
using SitePhotos.Services;
using SitePhotos.ViewModels;
using SitePhotos.Views;
using Velopack;

namespace SitePhotos;

public partial class App : Application
{
    private Importer? _importer;

    [STAThread]
    private static void Main(string[] args)
    {
        // Must run first: handles Velopack install/update/uninstall hooks, then returns.
        VelopackApp.Build().Run();

        var app = new App();
        app.InitializeComponent();
        app.Run();
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnUnhandled;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Error("Unhandled exception", args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        Log.Info("SitePhotos starting");

        // First run: confirm folders before doing anything.
        AppSettings settings;
        if (!AppSettings.Exists)
        {
            var setup = new SettingsWindow(AppSettings.Load(), firstRun: true);
            if (setup.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
            settings = setup.Result;
        }
        else
        {
            settings = AppSettings.Load();
        }

        Database db;
        try
        {
            System.IO.Directory.CreateDirectory(settings.LibraryFolder);
            db = new Database(LibraryPaths.Database(settings.LibraryFolder));
        }
        catch (Exception ex)
        {
            Log.Error("Could not open library", ex);
            MessageBox.Show(
                $"Couldn't open the photo library at:\n{settings.LibraryFolder}\n\n{ex.Message}\n\n" +
                "Check that the drive is connected, then start SitePhotos again.",
                "SitePhotos", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        _importer = new Importer(db, settings);
        var vm = new MainViewModel(db, settings, _importer);
        var window = new MainWindow(vm, settings);

        MainWindow = window;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        window.Show();

        await vm.ReloadAsync();
        _importer.Start();

        await Updater.CheckOnStartupAsync(window);
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("UI exception", e.Exception);
        MessageBox.Show(
            $"Something went wrong:\n\n{e.Exception.Message}\n\nDetails were saved to the log.",
            "SitePhotos", MessageBoxButton.OK, MessageBoxImage.Warning);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _importer?.Dispose();
        Log.Info("SitePhotos exiting");
        base.OnExit(e);
    }
}
