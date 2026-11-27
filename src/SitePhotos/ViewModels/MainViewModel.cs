using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using SitePhotos.Data;
using SitePhotos.Models;
using SitePhotos.Services;

namespace SitePhotos.ViewModels;

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly Database _db;
    private readonly AppSettings _settings;
    private int _reloadVersion;
    private int _previewVersion;

    public Importer Importer { get; }
    public ObservableCollection<DayGroup> Days { get; } = new();

    public MainViewModel(Database db, AppSettings settings, Importer importer)
    {
        _db = db;
        _settings = settings;
        Importer = importer;

        Importer.StatusChanged += msg => OnUi(() => StatusText = msg);
        Importer.PhotosImported += count => OnUi(() => _ = ReloadAsync());
    }

    public string LibraryFolder => _settings.LibraryFolder;

    // ---------------- filters ----------------

    private DateTime? _fromDate;
    public DateTime? FromDate
    {
        get => _fromDate;
        set { if (Set(ref _fromDate, value)) _ = ReloadAsync(); }
    }

    private DateTime? _toDate;
    public DateTime? ToDate
    {
        get => _toDate;
        set { if (Set(ref _toDate, value)) _ = ReloadAsync(); }
    }

    public void ClearDates()
    {
        _fromDate = null;
        _toDate = null;
        OnPropertyChanged(nameof(FromDate));
        OnPropertyChanged(nameof(ToDate));
        _ = ReloadAsync();
    }

    /// <summary>Quick ranges for the toolbar ("Last 7 days", etc.).</summary>
    public void SetLastDays(int days)
    {
        _fromDate = DateTime.Today.AddDays(-(days - 1));
        _toDate = DateTime.Today;
        OnPropertyChanged(nameof(FromDate));
        OnPropertyChanged(nameof(ToDate));
        _ = ReloadAsync();
    }

    // ---------------- status ----------------

    private string _statusText = "Starting…";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

    private string _countText = "";
    public string CountText { get => _countText; set => Set(ref _countText, value); }

    // ---------------- selection / preview ----------------

    private Photo? _selected;
    public Photo? Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            if (_selected != null) _selected.IsSelected = false;
            _selected = value;
            if (_selected != null) _selected.IsSelected = true;
            OnPropertyChanged();
            _ = LoadPreviewAsync(value);
        }
    }

    private ImageSource? _preview;
    public ImageSource? Preview { get => _preview; private set => Set(ref _preview, value); }

    private async Task LoadPreviewAsync(Photo? photo)
    {
        var version = ++_previewVersion;
        Preview = photo?.Thumb; // show the thumbnail instantly, then sharpen
        if (photo == null) return;

        var image = await Task.Run(() =>
        {
            try
            {
                if (!File.Exists(photo.PreviewPath))
                    ImageService.MakeJpeg(photo.FullPath, photo.PreviewPath, 1600);
                return ImageLoader.LoadFrozen(photo.PreviewPath, 0);
            }
            catch (Exception ex)
            {
                Log.Warn($"Preview failed for {photo.FullPath}", ex);
                return null;
            }
        });

        if (version == _previewVersion && image != null)
            Preview = image;
    }

    // ---------------- loading ----------------

    public async Task ReloadAsync()
    {
        var version = ++_reloadVersion;
        var from = FromDate;
        var to = ToDate;
        var selectedHash = Selected?.Hash;
        var root = _settings.LibraryFolder;

        var (photos, total) = await Task.Run(() =>
        {
            var list = _db.QueryPhotos(from, to);
            foreach (var p in list)
            {
                p.FullPath = Path.Combine(root, p.LibraryPath);
                p.ThumbPath = LibraryPaths.Thumb(root, p.Hash);
                p.PreviewPath = LibraryPaths.Preview(root, p.Hash);
            }
            return (list, _db.CountPhotos());
        });

        if (version != _reloadVersion) return; // a newer reload superseded this one

        Days.Clear();
        foreach (var g in photos.GroupBy(p => p.TakenAt.Date))
            Days.Add(new DayGroup { Date = g.Key, Photos = g.ToList() });

        var filtered = from.HasValue || to.HasValue;
        CountText = filtered
            ? $"{photos.Count:N0} of {total:N0} photos"
            : $"{total:N0} photos";

        Selected = selectedHash == null ? null : photos.FirstOrDefault(p => p.Hash == selectedHash);
    }

    // ---------------- plumbing ----------------

    private static void OnUi(Action a) => Application.Current?.Dispatcher.InvokeAsync(a);

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}
