using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using SitePhotos.Services;

namespace SitePhotos.Models;

public sealed class Photo : INotifyPropertyChanged
{
    public long Id { get; init; }
    public string Hash { get; init; } = "";

    /// <summary>Path relative to the library root, e.g. Photos\2026\2026-03\20260303_141502_ab12cd34.heic</summary>
    public string LibraryPath { get; init; } = "";

    /// <summary>Where it was first found (the iCloud folder). Informational only.</summary>
    public string OriginalPath { get; init; } = "";

    /// <summary>Camera-local wall-clock time (what the phone showed when the photo was taken).</summary>
    public DateTime TakenAt { get; init; }

    /// <summary>False if EXIF had no capture time and we fell back to the file's modified time.</summary>
    public bool TakenAtFromExif { get; init; }

    public string? TzOffset { get; init; }
    public double? Lat { get; init; }
    public double? Lon { get; init; }
    public double? Alt { get; init; }
    public double? Heading { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public string? Note { get; init; }

    // ---- filled in after loading, absolute paths ----
    public string FullPath { get; set; } = "";
    public string ThumbPath { get; set; } = "";
    public string PreviewPath { get; set; } = "";

    // ---- display helpers ----
    public bool HasGps => Lat.HasValue && Lon.HasValue;
    public string FileName => Path.GetFileName(LibraryPath);
    public string TimeText => TakenAt.ToString("h:mm tt", CultureInfo.CurrentCulture);
    public string TakenText =>
        TakenAt.ToString("dddd, MMM d, yyyy  h:mm:ss tt", CultureInfo.CurrentCulture)
        + (TakenAtFromExif ? "" : "  (file date, no EXIF)");

    /// <summary>Permit-sheet format: decimal degrees, 5 places.</summary>
    public string LatText => Lat?.ToString("F5", CultureInfo.InvariantCulture) ?? "—";
    public string LonText => Lon?.ToString("F5", CultureInfo.InvariantCulture) ?? "—";
    public string CoordsText => HasGps ? $"{LatText}, {LonText}" : "No GPS in this photo";
    public string AltText => Alt.HasValue ? $"{Alt.Value * 3.28084:F0} ft" : "—";
    public string HeadingText => Heading.HasValue ? $"{Heading.Value:F0}°" : "—";
    public string SizeText => Width > 0 ? $"{Width} × {Height}" : "—";

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    private ImageSource? _thumb;
    /// <summary>Loaded lazily. Bind with IsAsync=True so this runs off the UI thread.</summary>
    public ImageSource? Thumb => _thumb ??= ImageLoader.LoadFrozen(ThumbPath, 240);

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>One day's worth of photos, used as a row in the main grid.</summary>
public sealed class DayGroup
{
    public DateTime Date { get; init; }
    public List<Photo> Photos { get; init; } = new();
    public string Header =>
        $"{Date.ToString("dddd, MMMM d, yyyy", CultureInfo.CurrentCulture)}  ·  {Photos.Count} photo{(Photos.Count == 1 ? "" : "s")}";
}
