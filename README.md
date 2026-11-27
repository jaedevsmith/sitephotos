# SitePhotos: Milestone 1

A job-site photo library for Dad's Windows PC. New iPhone photos arrive through iCloud for Windows, get copied into an app-owned library, and show up in a grid grouped by day. You can filter by date range, see GPS coordinates, and copy them.

See the project docs `requirements.md` and `architecture-and-plan.md` for the full plan.

## What's in milestone 1
- First-run setup: confirm the iCloud Photos folder and the library folder.
- **Importer:** watches the iCloud folder, and also rescans at startup and every 15 min.
  - Skips iCloud placeholder files that haven't downloaded yet.
  - Skips files that changed in the last 15 s.
  - SHA-256 dedupe, so the same photo is never imported twice.
  - Copies to `Library\Photos\YYYY\YYYY-MM\YYYYMMDD_HHMMSS_<hash8>.heic`. The iCloud folder is never modified.
  - Reads EXIF capture time, GPS, elevation and compass heading.
  - Makes a 400 px JPEG thumbnail (HEIC via Magick.NET).
- **Browse:** day-grouped grid (virtualized), From/To date pickers, All dates / Last 7 / Last 30, and a "no GPS" badge.
- **Details pane:** larger preview (1600 px, made on demand), date/time, lat/long in permit format (`31.17249, -89.92071`) with a **Copy** button, elevation in feet, heading, Open original, and Show in folder.
- Log at `%LOCALAPPDATA%\SitePhotosData\log.txt`. Settings at `%LOCALAPPDATA%\SitePhotosData\settings.json`.

Not in this milestone: map, sites, notes, attachments, exclusion zones, backup. See the plan.

## Build, test, release (GitHub Actions + Velopack)
Nothing to install locally. GitHub builds it on a Windows runner.

| You want to… | Do this |
|---|---|
| **Test a build** | Push to `main`, then go to **Actions → latest run → Artifacts → SitePhotos-Setup-0.1.N**. Unzip it and run `SitePhotos-win-Setup.exe`. Dad's PC doesn't see these. |
| **Ship to Dad** | **Actions → Build & Release → Run workflow**. This publishes a GitHub Release, and Dad's installed copy offers the update on its next launch (or installs it when he closes the app). |
| **First install on Dad's PC** | Download `SitePhotos-win-Setup.exe` from the latest **Release** and run it. No admin rights or .NET install needed. |

The version is `0.1.<run number>`, set automatically, and it shows in the window title.

- **SmartScreen:** the installer is unsigned, so the first time Windows says "Windows protected your PC". Click **More info → Run anyway**. Updates after that are silent.
- **Install location:** `%LOCALAPPDATA%\SitePhotos` (managed by Velopack, wiped on uninstall).
- **Settings and log:** `%LOCALAPPDATA%\SitePhotosData` (survives updates and uninstall).
- **Photo library:** wherever he chose in Settings. Never touched by install, update or uninstall.

### Local dev (optional, on a Windows box with the .NET 8 SDK)
```powershell
dotnet run --project src\SitePhotos
```
Auto-update is skipped when running this way (the title shows `vdev`).

## Library layout
```
SitePhotos Library\
  sitephotos.db          SQLite (WAL mode). Back up with the app, not by copying while it's open.
  Photos\2026\2026-03\20260303_141502_ab12cd34.heic
  .thumbs\ab\ab12cd34....jpg     400 px thumbnails
  .previews\ab\ab12cd34....jpg   1600 px previews (generated when viewed)
```
Delete `.thumbs` / `.previews` any time and they'll regenerate. (Thumbnails regenerate on re-import, previews on view. A "rebuild thumbnails" button can come later.)

## Dad's one-time setup
1. **iPhone:** Settings → Privacy & Security → Location Services → Camera → *While Using the App*.
2. **iPhone:** Settings → [his name] → iCloud → Photos → *Sync this iPhone* on.
3. **PC:** install **iCloud for Windows** (Microsoft Store), sign in, turn on **Photos**.
4. **PC:** in iCloud Photos options, choose **download originals / full resolution** if offered. Otherwise files sit as cloud placeholders and SitePhotos will show "waiting on iCloud download".
5. Optional: iPhone Settings → Camera → Formats → *Most Compatible* (JPEG). Not required. SitePhotos reads HEIC.

## Test checklist
- [ ] First run shows Settings; "✓ Folder found" appears for the iCloud folder.
- [ ] Existing photos import; the status bar counts up; thumbnails appear grouped by day.
- [ ] Take a new photo on the iPhone → within a few minutes of iCloud syncing, it appears without clicking anything.
- [ ] Re-running "Check for new photos" imports nothing new (dedupe works).
- [ ] HEIC thumbnails are the right way up (portrait shots not sideways).
- [ ] A photo with GPS shows coordinates; Copy puts `lat, lon` on the clipboard with 5 decimals.
- [ ] Date range filter and "Last 7 days" work; "All dates" resets.
- [ ] Double-click opens the original in Windows Photos.
- [ ] Unplug the network / move the library → the app shows a clear message, not a crash.
