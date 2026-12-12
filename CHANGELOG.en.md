# What's new

## 2.8.97

### Standard edition

- The EXE is 12% smaller on .NET 10 (down from 26.2 to 23.1 MiB) and 15% smaller on .NET 11 (from 25.9 to 22.1 MiB).
- Switching from EXE to ZIP for in-app updates cut download sizes by about 70% to 8.0 MiB on .NET 10 and 7.7 MiB on .NET 11.
- SpaceSnoop now runs with just the .NET Desktop Runtime, without a separate ASP.NET Core installation.

### Portable edition with .NET included

- The EXE is 72% smaller on .NET 10 (down from 253.3 to 71.4 MiB) and 73% smaller on .NET 11 (from 267.9 to 73.6 MiB).
- The ZIP is 35% smaller on .NET 10 (down from 101.9 to 66.0 MiB) and 37% smaller on .NET 11 (from 108.4 to 67.9 MiB).

## 2.8.96

### Updates

- The update dialog shows the release notes and installation options the first time it opens.
- The banner and dialog display version numbers in X.Y.Z format.
- Downloads started from Settings can be cancelled and retried.
- The previous copy of the app is kept until the new version first displays its main window.
- If Windows still has the previous copy open, the new window stays responsive while cleanup retries.

## 2.8.95

### Interface language

- The interface is available in English: choose the language in the appearance settings, and it applies after a restart.
- Counted words follow the plural rules of the selected language, and file sizes use its format.

### Logs

- The logs page can open older log files with filters and paging.
- The logs page header is more compact.
- Log files are always written in English, and translations appear only on the logs page.
- The sync journal uses a new format, and the schedule still shows the history of earlier runs.

### Minor changes

- The window title and taskbar show the app version.
- Interface icons use less memory.
- About no longer shows the raw download table from the release description.

## 2.8.94

### Updates

- Automatic updates verify SHA-256 checksums, extract archives safely, and replace the executable on exit with rollback if the update fails.
- Update settings now let you set the background check interval, cancel an active download, and enable updates for builds that use the installed .NET runtime. Existing settings migrate automatically.
- The .NET 10 and .NET 11 builds share an update manifest. Each edition stays on its own platform channel.

## 2.8.93

### Scanning and the file tree

- NTFS scans of disks with few files and scans of small folders are faster. The window responds sooner on repeat scans.
- Repeat NTFS scans from the change journal carry over marks for the selected folder and preserve warnings about cleared marks after cancellation or navigation. Cancelling also stops subtree construction immediately.

### Deletion and sync

- The freed-space counter counts permanently deleted items separately from items sent to the Recycle Bin.
- Cancelling a sync saves a partial report in the log and shows it in Overview, even if cancellation arrives during the final operation.

## 2.8.92

### Deletion and sync

- When a selection contains both local and network items, Recycle Bin mode sends local items to the bin and permanently deletes only network items.
- Sending files to the Recycle Bin preserves their exact names, including trailing spaces and dots.
- Mirror sync checks and deletes each file on a network share through the same open handle and honours cancellation between files.

### Scanning and archiving

- The archive dialog opens correctly for a scanned folder and its subfolders.
- Repeat NTFS scans from the change journal account for alternate hard links in subfolders, discard incomplete snapshots, and fall back to a full scan for unsupported journal records.

### Settings and themes

- If an automatic restart fails after a theme update, the open window continues to save settings automatically.

## 2.8.91

### Startup and interface

- Startup is faster thanks to a simpler splash screen and deferred initialization of inactive pages and the disabled MCP server.
- Installed themes are checked for updates in the background on startup.

### Scanning and the file tree

- NTFS scanning, tree and treemap construction, duplicate detection, comparison, and export are faster. Large file trees use less memory.
- A repeat NTFS scan can update the tree from the change journal without reading the whole file table again.
- Scan settings offer direct physical-disk reads for fast NTFS scans. Encrypted and composite volumes fall back to regular reads automatically.

### Cleanup and archiving

- Temporary files and empty folders that disappear during cleanup no longer count as skipped items or errors.
- Adding a newly created ZIP to the tree reads its metadata in the background and keeps the window responsive.

## 2.8.90

### Themes

- Additional themes come in signed packages that you can install from the catalog or a local ZIP.
- The theme catalog has its own window with search, filters, palette previews, and updates for installed packages.
- The theme picker in Settings and on the welcome screen has aligned preview tiles, simpler controls, and a confirmation before removing packages.

## 2.8.89

### Scanning and the file tree

- Disk scans are faster and large file trees use less memory.
- The window stays responsive when a fast NTFS scan starts.

### Network storage

- Scan and Sync accept UNC paths and suggest servers and shares as you type.
- SpaceSnoop warns before deleting from a network folder if the files cannot be sent to the Recycle Bin.
- Scheduled mirror sync requires permission in the profile to delete extra files on a network share.

### Interface and settings

- You can choose how to delete files during first-run setup.
- Short lists of options on Settings, Sync, and Schedule are now visible directly on segmented controls.

## 2.8.88

### Scanning and the file tree

- Hiding or restoring items updates their share of disk usage in place without reordering large folders or clearing the selection.
- Fast NTFS scans handle local file times more accurately around time-zone and daylight-saving transitions.

### Sync and archiving

- Sync path checks, folder pairing during batch profile creation, and Overview preflight checks run in the background so slow or network drives leave the window responsive.
- When you archive a folder, the dialog shows progress while verifying the archive against the original. Sending the original to the Recycle Bin appears as a separate step.

## 2.8.87

### Interface and themes

- Added the Sublime theme.
- The title bar, welcome screen, and appearance settings now offer the same set of themes.

## 2.8.86

### Editions and updates

- A .NET 11 edition joins the main .NET 10 build with its own update channel.
- The Classic edition has moved to a separate archived release.
- The portable archive now contains one executable. Settings, logs, and downloaded updates stay next to it.
- Changing the data folder now saves the selected mode even when the original files remain in place.

### Interface and layout

- Settings, All Profiles, Schedule, and Diagnostics fit narrow windows and 160% font scaling without clipping buttons.
- The refresh button and F5 now refresh All Profiles and Schedule.
- The feature tiles in About have a clear hover state in all three themes.
- The deletion dialog updates its cancel button immediately when you request a stop.
