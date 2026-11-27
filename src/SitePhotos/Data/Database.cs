using System.Globalization;
using Microsoft.Data.Sqlite;
using SitePhotos.Models;

namespace SitePhotos.Data;

/// <summary>
/// SQLite storage. One file in the library folder. Schema is versioned with PRAGMA user_version;
/// later milestones add migrations (v2 = site files, exclusion zones, backups, FTS).
/// </summary>
public sealed class Database
{
    private const string TimeFormat = "yyyy-MM-dd'T'HH:mm:ss";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly string _connectionString;

    public Database(string dbPath)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
        }.ToString();
        Migrate();
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        Exec(c, "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;");
        return c;
    }

    private static void Exec(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private void Migrate()
    {
        using var c = Open();
        long version;
        using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "PRAGMA user_version;";
            version = (long)(cmd.ExecuteScalar() ?? 0L);
        }

        if (version < 1)
        {
            Exec(c, "PRAGMA journal_mode = WAL;");
            using var tx = c.BeginTransaction();
            using (var cmd = c.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    CREATE TABLE IF NOT EXISTS sites (
                        id           INTEGER PRIMARY KEY,
                        name         TEXT    NOT NULL DEFAULT 'Unnamed site',
                        picked_lat   REAL,
                        picked_lon   REAL,
                        centroid_lat REAL,
                        centroid_lon REAL,
                        first_seen   TEXT,
                        last_seen    TEXT,
                        ignored      INTEGER NOT NULL DEFAULT 0,
                        locked       INTEGER NOT NULL DEFAULT 0,
                        work_order   TEXT,
                        pwa_docket   TEXT,
                        permit_no    TEXT,
                        county       TEXT,
                        highway      TEXT,
                        station      TEXT,
                        notes        TEXT
                    );

                    CREATE TABLE IF NOT EXISTS photos (
                        id            INTEGER PRIMARY KEY,
                        hash          TEXT    NOT NULL UNIQUE,
                        library_path  TEXT    NOT NULL,
                        original_path TEXT    NOT NULL,
                        taken_at      TEXT    NOT NULL,
                        taken_at_exif INTEGER NOT NULL,
                        tz_offset     TEXT,
                        lat           REAL,
                        lon           REAL,
                        alt           REAL,
                        heading       REAL,
                        width         INTEGER,
                        height        INTEGER,
                        site_id       INTEGER REFERENCES sites(id) ON DELETE SET NULL,
                        is_personal   INTEGER NOT NULL DEFAULT 0,
                        note          TEXT,
                        imported_at   TEXT    NOT NULL
                    );
                    CREATE INDEX IF NOT EXISTS ix_photos_taken ON photos(taken_at);
                    CREATE INDEX IF NOT EXISTS ix_photos_site  ON photos(site_id);

                    -- Files already seen in the iCloud folder, so rescans don't re-hash thousands of photos.
                    CREATE TABLE IF NOT EXISTS source_files (
                        path    TEXT    PRIMARY KEY,
                        size    INTEGER NOT NULL,
                        mtime   INTEGER NOT NULL,
                        hash    TEXT    NOT NULL,
                        seen_at TEXT    NOT NULL
                    );

                    PRAGMA user_version = 1;
                    """;
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    // ---------------- import bookkeeping ----------------

    public Dictionary<string, (long Size, long Mtime)> LoadSourceIndex()
    {
        var result = new Dictionary<string, (long, long)>(StringComparer.OrdinalIgnoreCase);
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT path, size, mtime FROM source_files;";
        using var r = cmd.ExecuteReader();
        while (r.Read())
            result[r.GetString(0)] = (r.GetInt64(1), r.GetInt64(2));
        return result;
    }

    public void RecordSource(string path, long size, long mtime, string hash)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT INTO source_files (path, size, mtime, hash, seen_at)
            VALUES ($p, $s, $m, $h, $t)
            ON CONFLICT(path) DO UPDATE SET size = $s, mtime = $m, hash = $h, seen_at = $t;
            """;
        cmd.Parameters.AddWithValue("$p", path);
        cmd.Parameters.AddWithValue("$s", size);
        cmd.Parameters.AddWithValue("$m", mtime);
        cmd.Parameters.AddWithValue("$h", hash);
        cmd.Parameters.AddWithValue("$t", DateTime.Now.ToString(TimeFormat, Inv));
        cmd.ExecuteNonQuery();
    }

    public bool HashExists(string hash)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT 1 FROM photos WHERE hash = $h LIMIT 1;";
        cmd.Parameters.AddWithValue("$h", hash);
        return cmd.ExecuteScalar() != null;
    }

    public void InsertPhoto(Photo p)
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO photos
                (hash, library_path, original_path, taken_at, taken_at_exif, tz_offset,
                 lat, lon, alt, heading, width, height, imported_at)
            VALUES ($hash, $lib, $orig, $taken, $exif, $tz, $lat, $lon, $alt, $hdg, $w, $h, $imp);
            """;
        cmd.Parameters.AddWithValue("$hash", p.Hash);
        cmd.Parameters.AddWithValue("$lib", p.LibraryPath);
        cmd.Parameters.AddWithValue("$orig", p.OriginalPath);
        cmd.Parameters.AddWithValue("$taken", p.TakenAt.ToString(TimeFormat, Inv));
        cmd.Parameters.AddWithValue("$exif", p.TakenAtFromExif ? 1 : 0);
        cmd.Parameters.AddWithValue("$tz", (object?)p.TzOffset ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$lat", (object?)p.Lat ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$lon", (object?)p.Lon ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$alt", (object?)p.Alt ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$hdg", (object?)p.Heading ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$w", p.Width);
        cmd.Parameters.AddWithValue("$h", p.Height);
        cmd.Parameters.AddWithValue("$imp", DateTime.Now.ToString(TimeFormat, Inv));
        cmd.ExecuteNonQuery();
    }

    // ---------------- browsing ----------------

    public long CountPhotos()
    {
        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM photos WHERE is_personal = 0;";
        return (long)(cmd.ExecuteScalar() ?? 0L);
    }

    /// <summary>Photos taken between the two dates (inclusive, by camera-local date), newest first.</summary>
    public List<Photo> QueryPhotos(DateTime? fromDate, DateTime? toDate)
    {
        var list = new List<Photo>();
        using var c = Open();
        using var cmd = c.CreateCommand();

        var sql = """
            SELECT id, hash, library_path, original_path, taken_at, taken_at_exif, tz_offset,
                   lat, lon, alt, heading, width, height, note
            FROM photos
            WHERE is_personal = 0
            """;
        if (fromDate.HasValue)
        {
            sql += " AND taken_at >= $from";
            cmd.Parameters.AddWithValue("$from", fromDate.Value.Date.ToString(TimeFormat, Inv));
        }
        if (toDate.HasValue)
        {
            sql += " AND taken_at < $to";
            cmd.Parameters.AddWithValue("$to", toDate.Value.Date.AddDays(1).ToString(TimeFormat, Inv));
        }
        cmd.CommandText = sql + " ORDER BY taken_at DESC;";

        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new Photo
            {
                Id = r.GetInt64(0),
                Hash = r.GetString(1),
                LibraryPath = r.GetString(2),
                OriginalPath = r.GetString(3),
                TakenAt = DateTime.ParseExact(r.GetString(4), TimeFormat, Inv),
                TakenAtFromExif = r.GetInt64(5) != 0,
                TzOffset = r.IsDBNull(6) ? null : r.GetString(6),
                Lat = NullableDouble(r, 7),
                Lon = NullableDouble(r, 8),
                Alt = NullableDouble(r, 9),
                Heading = NullableDouble(r, 10),
                Width = r.IsDBNull(11) ? 0 : r.GetInt32(11),
                Height = r.IsDBNull(12) ? 0 : r.GetInt32(12),
                Note = r.IsDBNull(13) ? null : r.GetString(13),
            });
        }
        return list;
    }

    private static double? NullableDouble(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);
}
