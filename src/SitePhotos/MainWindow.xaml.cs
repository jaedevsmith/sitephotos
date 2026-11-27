using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using SitePhotos.Models;
using SitePhotos.Services;
using SitePhotos.ViewModels;
using SitePhotos.Views;

namespace SitePhotos;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly AppSettings _settings;

    public MainWindow(MainViewModel vm, AppSettings settings)
    {
        InitializeComponent();
        _vm = vm;
        _settings = settings;
        DataContext = vm;
        Title += $"   (v{Updater.CurrentVersion})";
    }

    // ---------------- toolbar ----------------

    private void ClearDates_Click(object sender, RoutedEventArgs e) => _vm.ClearDates();
    private void Last7_Click(object sender, RoutedEventArgs e) => _vm.SetLastDays(7);
    private void Last30_Click(object sender, RoutedEventArgs e) => _vm.SetLastDays(30);

    private async void ScanNow_Click(object sender, RoutedEventArgs e)
    {
        await _vm.Importer.ScanAsync();
        await _vm.ReloadAsync();
    }

    private void OpenLibrary_Click(object sender, RoutedEventArgs e) => OpenWithShell(_settings.LibraryFolder);

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        // Edit a copy so the running importer isn't affected until restart.
        var copy = new AppSettings { SourceFolder = _settings.SourceFolder, LibraryFolder = _settings.LibraryFolder };
        var dlg = new SettingsWindow(copy, firstRun: false) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var r = MessageBox.Show(this,
            "Settings saved. SitePhotos needs to restart to use the new folders.\n\nRestart now?",
            "SitePhotos", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes && Environment.ProcessPath is { } exe)
        {
            Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
            Application.Current.Shutdown();
        }
    }

    // ---------------- grid ----------------

    private void Thumb_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: Photo photo }) return;
        _vm.Selected = photo;
        if (e.ClickCount == 2) OpenWithShell(photo.FullPath);
    }

    private void Preview_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && _vm.Selected is { } p) OpenWithShell(p.FullPath);
    }

    // ---------------- details ----------------

    private void CopyCoords_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { HasGps: true } p) return;
        try
        {
            Clipboard.SetText($"{p.LatText}, {p.LonText}");
            _vm.StatusText = $"Copied {p.LatText}, {p.LonText}";
        }
        catch (Exception ex)
        {
            // Clipboard can be briefly locked by another app.
            Log.Warn("Clipboard copy failed", ex);
            _vm.StatusText = "Couldn't copy. Try again.";
        }
    }

    private void OpenOriginal_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is { } p) OpenWithShell(p.FullPath);
    }

    private void ShowInFolder_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.Selected is not { } p || !File.Exists(p.FullPath)) return;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{p.FullPath}\"") { UseShellExecute = true });
    }

    private void OpenWithShell(string path)
    {
        try
        {
            if (!File.Exists(path) && !System.IO.Directory.Exists(path))
            {
                MessageBox.Show(this, $"Not found:\n{path}", "SitePhotos", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Warn($"Could not open {path}", ex);
            MessageBox.Show(this, $"Windows couldn't open:\n{path}\n\n{ex.Message}", "SitePhotos",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
