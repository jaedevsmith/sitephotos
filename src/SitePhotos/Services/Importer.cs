using System.Globalization;
using System.Security.Cryptography;
using SitePhotos.Data;
using SitePhotos.Models;

namespace SitePhotos.Services;

/// <summary>
/// Watches the iCloud Photos folder and copies new photos into the library.
/// FileSystemWatcher is unreliable on cloud-synced folders, so we also do a full
/// rescan at startup and every 15 minutes. Already-seen files are skipped by
/// path + size + modified time, so rescans are cheap.
/// </summary>
public sealed class Importer : IDisposable
{
    private static readonly HashSet<string> StillExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".heic", ".heif", ".jpg", ".jpeg", ".png",
    };

    // Windows cloud-file attributes: the file is a placeholder that hasn't been downloaded yet.
    private const FileAttributes RecallOnOpen = (FileAttributes)0x00040000;
    private const FileAttributes RecallOnDataAccess = (FileAttributes)0x00400000;
    private const FileAttributes PlaceholderMask = FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess;

    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(15);
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly Database _db;
    private readonly AppSettings _settings;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HashSet<string> _failedPaths = new(StringComparer.OrdinalIgnoreCase);

    private FileSystemWatcher? _watcher;
    private System.Threading.Timer? _debounce;
    private System.Threading.Timer? _periodic;

    /// <summary>Human-readable progress for the status bar. Raised on a background thread.</summary>
    public event Action<string>? StatusChanged;

    /// <summary>Raised (background thread) after a scan that added at least one photo.</summary>
    public event Action<int>? PhotosImported;

    public Importer(Database db, AppSettings settings)
    {
        _db = db;
        _settings = settings;
    }

    public void Start()
    {
        _debounce = new System.Threading.Timer(_ => _ = ScanAsync(), null, Timeout.Infinite, Timeout.Infinite);

        if (System.IO.Directory.Exists(_settings.SourceFolder))
        {
            try
            {
                _watcher = new FileSystemWatcher(_settings.SourceFolder)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite
                                 | NotifyFilters.Size | NotifyFilters.Attributes,
                    InternalBufferSize = 64 * 1024,
                };
                _watcher.Created += OnFileEvent;
                _watcher.Changed += OnFileEvent;
                _watcher.Renamed += OnFileEvent;
                _watcher.Error += (_, e) =>
                {
                    Log.Warn("File watcher error; will rely on rescans", e.GetException());
                    ScheduleScan();
                };
                _watcher.EnableRaisingEvents = true;
            }
            catch (Exception ex)
            {
                Log.Warn("Could not start file watcher; periodic rescans only", ex);
            }
        }

        // First scan shortly after startup, then every 15 minutes.
        _periodic = new System.Threading.Timer(_ => _ = ScanAsync(), null,
            TimeSpan.FromSeconds(3), TimeSpan.FromMinutes(15));
    }

    private void OnFileEvent(object? sender, FileSystemEventArgs e) => ScheduleScan();

    /// <summary>Waits for activity to settle (iCloud writes files in bursts), then scans.</summary>
    private void ScheduleScan() =>
        _debounce?.Change(TimeSpan.FromSeconds(20), Timeout.InfiniteTimeSpan);

    /// <summary>Runs one scan. If a scan is already running, returns immediately.</summary>
    public async Task<int> ScanAsync()
    {
        if (!await _gate.WaitAsync(0)) return 0;
        try
        {
            return await Task.Run(ScanCore);
        }
        catch (Exception ex)
        {
            Log.Error("Scan failed", ex);
            Report($"Import error: {ex.Message}");
            return 0;
        }
        finally
        {
            _gate.Release();
        }
    }

    private int ScanCore()
    {
        var source = _settings.SourceFolder;
        if (!System.IO.Directory.Exists(source))
        {
            Report($"iCloud photo folder not found: {source}  (check Settings)");
            return 0;
        }

        Report("Checking for new photos…");
        var known = _db.LoadSourceIndex();

        var files = System.IO.Directory
            .EnumerateFiles(source, "*", new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
            })
            .Where(f => StillExtensions.Contains(System.IO.Path.GetExtension(f)))
            .ToList();

        int added = 0, duplicates = 0, waiting = 0, failed = 0, checkedCount = 0;

        foreach (var path in files)
        {
            checkedCount++;
            FileInfo fi;
            try
            {
                fi = new FileInfo(path);
                if (!fi.Exists) continue;
            }
            catch
            {
                continue;
            }

            long mtime = fi.LastWriteTimeUtc.Ticks;
            if (known.TryGetValue(path, out var k) && k.Size == fi.Length && k.Mtime == mtime)
                continue; // already handled

            // Not downloaded yet, or still being written: try again next scan.
            if ((fi.Attributes & PlaceholderMask) != 0 || DateTime.UtcNow - fi.LastWriteTimeUtc < SettleTime)
            {
                waiting++;
                continue;
            }

            if (checkedCount % 10 == 0)
                Report($"Importing… checked {checkedCount:N0} of {files.Count:N0}, {added} new");

            try
            {
                switch (ImportOne(fi, mtime))
                {
                    case ImportResult.Added: added++; break;
                    case ImportResult.Duplicate: duplicates++; break;
                }
                _failedPaths.Remove(path);
            }
            catch (IOException ex)
            {
                // Usually "file in use" while iCloud is still writing.
                waiting++;
                Log.Info($"Will retry (in use?): {path}: {ex.Message}");
            }
            catch (Exception ex)
            {
                failed++;
                if (_failedPaths.Add(path)) // log each bad file once per session
                    Log.Error($"Import failed: {path}", ex);
            }
        }

        var msg = added > 0 ? $"Imported {added} new photo{(added == 1 ? "" : "s")}." : "No new photos.";
        if (waiting > 0) msg += $"  {waiting} waiting on iCloud download.";
        if (failed > 0) msg += $"  {failed} could not be imported (see log).";
        msg += $"  Last check {DateTime.Now:h:mm tt}.";
        Report(msg);
        Log.Info($"Scan: {files.Count} files, {added} added, {duplicates} duplicates, {waiting} waiting, {failed} failed");

        if (added > 0) PhotosImported?.Invoke(added);
        return added;
    }

    private enum ImportResult { Added, Duplicate }

    private ImportResult ImportOne(FileInfo fi, long mtime)
    {
        var hash = HashFile(fi.FullName);

        if (_db.HashExists(hash))
        {
            _db.RecordSource(fi.FullName, fi.Length, mtime, hash);
            return ImportResult.Duplicate;
        }

        var exif = ExifReader.Read(fi.FullName);
        var taken = exif.TakenAt ?? fi.LastWriteTime;
        var ext = fi.Extension.ToLowerInvariant();

        var relative = System.IO.Path.Combine(
            "Photos",
            taken.ToString("yyyy", Inv),
            taken.ToString("yyyy-MM", Inv),
            $"{taken.ToString("yyyyMMdd_HHmmss", Inv)}_{hash[..8]}{ext}");
        var dest = System.IO.Path.Combine(_settings.LibraryFolder, relative);

        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(dest)!);
        if (!File.Exists(dest))
        {
            var tmp = dest + ".part";
            File.Copy(fi.FullName, tmp, overwrite: true);
            File.Move(tmp, dest);
        }

        int width = 0, height = 0;
        try
        {
            (width, height) = ImageService.MakeJpeg(dest, LibraryPaths.Thumb(_settings.LibraryFolder, hash), 400);
        }
        catch (Exception ex)
        {
            Log.Warn($"Thumbnail failed for {dest}", ex);
        }

        _db.InsertPhoto(new Photo
        {
            Hash = hash,
            LibraryPath = relative,
            OriginalPath = fi.FullName,
            TakenAt = taken,
            TakenAtFromExif = exif.TakenAt.HasValue,
            TzOffset = exif.TzOffset,
            Lat = exif.Lat,
            Lon = exif.Lon,
            Alt = exif.Alt,
            Heading = exif.Heading,
            Width = width,
            Height = height,
        });
        _db.RecordSource(fi.FullName, fi.Length, mtime, hash);
        return ImportResult.Added;
    }

    private static string HashFile(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, bufferSize: 1 << 20);
        return Convert.ToHexString(SHA256.HashData(fs)).ToLowerInvariant();
    }

    private void Report(string message) => StatusChanged?.Invoke(message);

    public void Dispose()
    {
        _watcher?.Dispose();
        _debounce?.Dispose();
        _periodic?.Dispose();
    }
}
