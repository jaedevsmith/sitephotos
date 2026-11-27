using System.Windows;
using Microsoft.Win32;
using SitePhotos.Services;

namespace SitePhotos.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;

    /// <summary>The saved settings (same instance that was passed in).</summary>
    public AppSettings Result => _settings;

    public SettingsWindow(AppSettings settings, bool firstRun)
    {
        InitializeComponent();
        _settings = settings;

        SourceBox.Text = settings.SourceFolder;
        LibraryBox.Text = settings.LibraryFolder;
        SourceBox.TextChanged += (_, _) => UpdateSourceHint();
        UpdateSourceHint();

        if (firstRun)
        {
            WelcomeText.Visibility = Visibility.Visible;
            SaveButton.Content = "Start";
        }
    }

    private void UpdateSourceHint()
    {
        SourceHint.Text = System.IO.Directory.Exists(SourceBox.Text.Trim())
            ? "✓ Folder found."
            : "⚠ Folder not found. Install iCloud for Windows and turn on Photos, or browse to where your iPhone photos sync.";
    }

    private void BrowseSource_Click(object sender, RoutedEventArgs e) => Browse(SourceBox, "Choose the iCloud Photos folder");
    private void BrowseLibrary_Click(object sender, RoutedEventArgs e) => Browse(LibraryBox, "Choose where to keep the SitePhotos library");

    private void Browse(System.Windows.Controls.TextBox box, string title)
    {
        var dlg = new OpenFolderDialog { Title = title };
        if (System.IO.Directory.Exists(box.Text)) dlg.InitialDirectory = box.Text;
        if (dlg.ShowDialog(this) == true) box.Text = dlg.FolderName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var source = SourceBox.Text.Trim();
        var library = LibraryBox.Text.Trim();

        if (string.IsNullOrEmpty(library))
        {
            MessageBox.Show(this, "Please choose a library folder.", "SitePhotos");
            return;
        }

        var full = (string p) => System.IO.Path.GetFullPath(p).TrimEnd('\\') + "\\";
        if (!string.IsNullOrEmpty(source) &&
            (full(library).StartsWith(full(source), StringComparison.OrdinalIgnoreCase) ||
             full(source).StartsWith(full(library), StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "The library folder can't be inside the iCloud folder (or the other way around).",
                "SitePhotos", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            System.IO.Directory.CreateDirectory(library);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Couldn't create the library folder:\n{ex.Message}", "SitePhotos",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        _settings.SourceFolder = source;
        _settings.LibraryFolder = library;
        _settings.Save();
        DialogResult = true;
    }
}
