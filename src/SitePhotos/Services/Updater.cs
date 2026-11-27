using System.Windows;
using Velopack;
using Velopack.Sources;

namespace SitePhotos.Services;

/// <summary>
/// Auto-update from GitHub Releases (public repo, so no token needed).
/// Only does anything when running from an installed copy, not from `dotnet run`.
/// </summary>
public static class Updater
{
    public const string RepoUrl = "https://github.com/jaedevsmith/sitephotos";

    private static UpdateManager CreateManager() =>
        new(new GithubSource(RepoUrl, accessToken: null, prerelease: false));

    /// <summary>Version string for display, e.g. "0.1.12" (or "dev" when not installed).</summary>
    public static string CurrentVersion
    {
        get
        {
            try
            {
                var mgr = CreateManager();
                return mgr.IsInstalled ? mgr.CurrentVersion?.ToString() ?? "?" : "dev";
            }
            catch
            {
                return "dev";
            }
        }
    }

    /// <summary>
    /// Checks GitHub quietly. If there's an update, downloads it in the background, then asks.
    /// "Not now" installs it the next time SitePhotos is closed.
    /// </summary>
    public static async Task CheckOnStartupAsync(Window owner)
    {
        try
        {
            var mgr = CreateManager();
            if (!mgr.IsInstalled) return;

            var update = await mgr.CheckForUpdatesAsync();
            if (update == null) return;

            var newVersion = update.TargetFullRelease.Version.ToString();
            Log.Info($"Update available: {newVersion}; downloading");
            await mgr.DownloadUpdatesAsync(update);

            var answer = MessageBox.Show(owner,
                $"A new version of SitePhotos ({newVersion}) is ready.\n\n" +
                "Install it now? SitePhotos will close and reopen in a few seconds.\n\n" +
                "Choose No to install it automatically the next time you close SitePhotos.",
                "SitePhotos update", MessageBoxButton.YesNo, MessageBoxImage.Information);

            if (answer == MessageBoxResult.Yes)
            {
                Log.Info($"Applying update {newVersion} now");
                mgr.ApplyUpdatesAndRestart(update.TargetFullRelease);
            }
            else
            {
                Log.Info($"Update {newVersion} will apply on exit");
                mgr.WaitExitThenApplyUpdates(update.TargetFullRelease, silent: true, restart: false);
            }
        }
        catch (Exception ex)
        {
            // No internet, GitHub rate limit, etc. Never bother Dad about it.
            Log.Warn("Update check failed", ex);
        }
    }
}
