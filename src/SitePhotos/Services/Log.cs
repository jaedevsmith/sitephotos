namespace SitePhotos.Services;

/// <summary>Tiny append-only log at %LOCALAPPDATA%\SitePhotosData\log.txt (for remote support).</summary>
public static class Log
{
    private static readonly object Gate = new();
    private static string LogFile => Path.Combine(AppSettings.AppDataDir, "log.txt");

    public static void Info(string message) => Write("INFO", message, null);
    public static void Warn(string message, Exception? ex = null) => Write("WARN", message, ex);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    private static void Write(string level, string message, Exception? ex)
    {
        try
        {
            lock (Gate)
            {
                System.IO.Directory.CreateDirectory(AppSettings.AppDataDir);
                var fi = new FileInfo(LogFile);
                if (fi.Exists && fi.Length > 5_000_000)
                    File.Move(LogFile, LogFile + ".old", overwrite: true);

                var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}";
                if (ex != null) line += Environment.NewLine + "    " + ex;
                File.AppendAllText(LogFile, line + Environment.NewLine);
            }
        }
        catch
        {
            // Logging must never take the app down.
        }
    }
}
