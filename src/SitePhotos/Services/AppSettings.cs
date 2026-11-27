using System.Text.Json;

namespace SitePhotos.Services;

/// <summary>User settings, stored as JSON in %LOCALAPPDATA%\SitePhotosData\settings.json.</summary>
public sealed class AppSettings
{
    /// <summary>Where iCloud for Windows drops photos. The app only reads from here.</summary>
    public string SourceFolder { get; set; } = DefaultSourceFolder;

    /// <summary>App-owned library: copies of originals, thumbnails, and the database.</summary>
    public string LibraryFolder { get; set; } = DefaultLibraryFolder;

    public static string DefaultSourceFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "iCloud Photos", "Photos");

    public static string DefaultLibraryFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "SitePhotos Library");

    public static string AppDataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SitePhotosData"); // NOT "SitePhotos": that is the installer's folder and gets wiped on uninstall

    private static string SettingsFile => Path.Combine(AppDataDir, "settings.json");

    public static bool Exists => File.Exists(SettingsFile);

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFile))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsFile)) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            Log.Error("Could not read settings; using defaults", ex);
        }
        return new AppSettings();
    }

    public void Save()
    {
        System.IO.Directory.CreateDirectory(AppDataDir);
        File.WriteAllText(SettingsFile, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
