namespace SpaceSnoop.Wpf.Bootstrap;

internal static partial class AppLog
{
    [LoggerMessage(
        EventId = 1000,
        Level = LogLevel.Information,
        Message = "Scan started: {Path} (multithreaded: {Multithreaded}, threads: {Parallelism})")]
    public static partial void ScanStarted(this ILogger logger, string path, bool multithreaded, int parallelism);

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Information,
        Message = "Scan completed: {Path} – {Bytes} B, files: {Files}, directories: {Directories}, elapsed {ElapsedMs} ms")]
    public static partial void ScanCompleted(this ILogger logger, string path, long bytes, int files, int directories, long elapsedMs);

    [LoggerMessage(EventId = 1002, Level = LogLevel.Information, Message = "Scan cancelled: {Path}")]
    public static partial void ScanCancelled(this ILogger logger, string path);

    [LoggerMessage(EventId = 1003, Level = LogLevel.Error, Message = "Scan failed: {Path}")]
    public static partial void ScanFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1004, Level = LogLevel.Debug, Message = "Deletion requested, but no items are marked")]
    public static partial void NothingMarkedForDeletion(this ILogger logger);

    [LoggerMessage(
        EventId = 1005,
        Level = LogLevel.Information,
        Message = "Requested deletion of {Count} marked item(s) (permanent: {Permanent})")]
    public static partial void DeletionRequested(this ILogger logger, int count, bool permanent);

    [LoggerMessage(
        EventId = 1006,
        Level = LogLevel.Debug,
        Message = "Deletion result applied to tree: removed {Count} nodes")]
    public static partial void DeletionResultApplied(this ILogger logger, int count);

    [LoggerMessage(EventId = 1050, Level = LogLevel.Information, Message = "Duplicate search started: {Path}, threshold {MinSize} B")]
    public static partial void DuplicateSearchStarted(this ILogger logger, string path, long minSize);

    [LoggerMessage(EventId = 1051, Level = LogLevel.Information, Message = "Duplicate search finished: {Groups} groups, reclaimable {ReclaimableBytes} B, examined {Examined}")]
    public static partial void DuplicateSearchFinished(this ILogger logger, int groups, long reclaimableBytes, int examined);

    [LoggerMessage(EventId = 1052, Level = LogLevel.Information, Message = "Duplicate search cancelled")]
    public static partial void DuplicateSearchCancelled(this ILogger logger);

    [LoggerMessage(EventId = 1053, Level = LogLevel.Error, Message = "Duplicate search failed")]
    public static partial void DuplicateSearchFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 1007,
        Level = LogLevel.Warning,
        Message = "Failed to load drive usage sizes")]
    public static partial void DriveSizesFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 1008,
        Level = LogLevel.Information,
        Message = "Single-threaded traversal: {Path} resides on a seek-penalized volume (requested threads: {Requested})")]
    public static partial void ScanMediaLimited(this ILogger logger, string path, int requested);

    [LoggerMessage(
        EventId = 1009,
        Level = LogLevel.Debug,
        Message = "Scan phases: traversal {WalkMs} ms, UI apply {ApplyMs} ms")]
    public static partial void ScanPhases(this ILogger logger, long walkMs, long applyMs);

    [LoggerMessage(
        EventId = 1010,
        Level = LogLevel.Information,
        Message = "$MFT traversal unavailable for \"{Path}\" ({Availability}); falling back to directory traversal")]
    public static partial void MftUnavailable(this ILogger logger, string path, MftAvailability availability);

    [LoggerMessage(EventId = 1011, Level = LogLevel.Warning, Message = "$MFT traversal failed for \"{Path}\"; falling back to directory traversal")]
    public static partial void MftFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(
        EventId = 1012,
        Level = LogLevel.Warning,
        Message = "$MFT traversal for \"{Path}\" incomplete: {Dropped} object(s) omitted "
            + "({DroppedBytes} B), {Partial} partial record(s), {UnknownSize} without size; {Report}")]
    public static partial void MftScanIncomplete(
        this ILogger logger,
        string path,
        long dropped,
        long droppedBytes,
        long partial,
        long unknownSize,
        string report);

    [LoggerMessage(
        EventId = 1013,
        Level = LogLevel.Information,
        Message = "$MFT traversal is restricted by settings to whole drives; \"{Path}\" will use directory traversal")]
    public static partial void MftSkippedForSubdirectory(this ILogger logger, string path);

    [LoggerMessage(
        EventId = 1023,
        Level = LogLevel.Warning,
        Message = "$MFT traversal for \"{Path}\": direct physical disk mode unavailable, falling back to volume reader ({Reason})")]
    public static partial void MftRawDiskFallback(this ILogger logger, string path, string reason);

    [LoggerMessage(
        EventId = 1014,
        Level = LogLevel.Information,
        Message = "Previous scan result \"{Path}\" released before rescan, GC took {CollectMs} ms")]
    public static partial void ScanPreviousReleased(this ILogger logger, string path, long collectMs);

    [LoggerMessage(
        EventId = 1015,
        Level = LogLevel.Information,
        Message = "Previous scan result \"{Path}\" retained until rescan completes because it contains deletion marks")]
    public static partial void ScanPreviousKeptForMarks(this ILogger logger, string path);

    [LoggerMessage(
        EventId = 1016,
        Level = LogLevel.Debug,
        Message = "Post-scan memory returned to OS in {ElapsedMs} ms: heap {HeapBytes} B, committed {CommittedBytes} B")]
    public static partial void ScanMemoryReturned(this ILogger logger, long elapsedMs, long heapBytes, long committedBytes);

    [LoggerMessage(
        EventId = 1018,
        Level = LogLevel.Debug,
        Message = "Post-scan compaction skipped: memory load {LoadBytes} B is below GC threshold {ThresholdBytes} B")]
    public static partial void ScanMemoryReturnSkipped(this ILogger logger, long loadBytes, long thresholdBytes);

    [LoggerMessage(
        EventId = 1022,
        Level = LogLevel.Debug,
        Message = "Requested background memory reclaim after $MFT in {ElapsedMs} ms: heap {HeapBytes} B, committed {CommittedBytes} B")]
    public static partial void ScanMftMemoryReclaimRequested(this ILogger logger, long elapsedMs, long heapBytes, long committedBytes);

    [LoggerMessage(EventId = 1019, Level = LogLevel.Information, Message = "Full scan export saved: {Path}, files {Files}, directories {Directories}")]
    public static partial void ScanExportCompleted(this ILogger logger, string path, int files, int directories);

    [LoggerMessage(EventId = 1020, Level = LogLevel.Error, Message = "Failed to save full scan export: {Path}")]
    public static partial void ScanExportFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1021, Level = LogLevel.Warning, Message = "Failed to remove temporary full export file: {Path}")]
    public static partial void ScanExportTemporaryFileCleanupFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(
        EventId = 1017,
        Level = LogLevel.Warning,
        Message = "Scan \"{Path}\": failed to read {Count} directories (elevated: {Elevated}); stack trace logged on first skip")]
    public static partial void ScanDirectoriesUnread(this ILogger logger, string path, long count, bool elevated);

    [LoggerMessage(EventId = 1228, Level = LogLevel.Information, Message = "Scan \"{Path}\" not started: root is a reparse link whose target is not traversed")]
    public static partial void ScanRootLinkRejected(this ILogger logger, string path);

    [LoggerMessage(
        EventId = 1100,
        Level = LogLevel.Information,
        Message = "Deletion {Run} started: {Count} item(s), {BytesText} (permanent: {Permanent})")]
    public static partial void DeletionStarted(this ILogger logger, string run, int count, string bytesText, bool permanent);

    [LoggerMessage(EventId = 1101, Level = LogLevel.Warning, Message = "Failed to delete: {Path}")]
    public static partial void DeleteItemFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1102, Level = LogLevel.Warning, Message = "Skipped (path not found): {Path}")]
    public static partial void DeleteItemMissing(this ILogger logger, string path);

    [LoggerMessage(
        EventId = 1103,
        Level = LogLevel.Information,
        Message = "Deletion {Run} finished (cancelled: {Cancelled}): succeeded {Deleted}, failed {Failed}, freed {FreedText}")]
    public static partial void DeletionFinished(this ILogger logger, string run, bool cancelled, int deleted, int failed, string freedText);

    [LoggerMessage(EventId = 1104, Level = LogLevel.Warning, Message = "Deletion log cannot be written: {Path}")]
    public static partial void DeletionLogWriteFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(
        EventId = 1105,
        Level = LogLevel.Debug,
        Message = "Deletion {Run}: batch {Ordinal} of {Total} started, items {Range}")]
    public static partial void DeleteChunkStarted(this ILogger logger, string run, int ordinal, int total, string range);

    [LoggerMessage(
        EventId = 1106,
        Level = LogLevel.Debug,
        Message = "Deletion {Run}: batch {Ordinal} of {Total} finished in {ElapsedMs} ms, items {Range} (retried individually: {Retried})")]
    public static partial void DeleteChunkFinished(this ILogger logger, string run, int ordinal, int total, string range, long elapsedMs, bool retried);

    [LoggerMessage(
        EventId = 1107,
        Level = LogLevel.Warning,
        Message = "Deletion {Run}: batch {Ordinal} of {Total} took {ElapsedMs} ms (threshold {ThresholdMs} ms), items {Range}")]
    public static partial void DeleteChunkSlow(this ILogger logger, string run, int ordinal, int total, string range, long elapsedMs, int thresholdMs);

    [LoggerMessage(
        EventId = 1108,
        Level = LogLevel.Error,
        Message = "Deletion {Run} aborted due to error at {Processed} of {Count} item(s)")]
    public static partial void DeletionFailed(this ILogger logger, Exception exception, string run, int processed, int count);

    [LoggerMessage(EventId = 1200, Level = LogLevel.Information, Message = "Comparison started: \"{Left}\" <-> \"{Right}\"")]
    public static partial void CompareStarted(this ILogger logger, string left, string right);

    [LoggerMessage(
        EventId = 1201,
        Level = LogLevel.Information,
        Message = "Comparison completed: {Total} entries, elapsed {ElapsedMs} ms")]
    public static partial void CompareFinished(this ILogger logger, int total, long elapsedMs);

    [LoggerMessage(EventId = 1202, Level = LogLevel.Information, Message = "Hashing changed files started")]
    public static partial void HashStarted(this ILogger logger);

    [LoggerMessage(EventId = 1203, Level = LogLevel.Information, Message = "Hashing completed in {ElapsedMs} ms")]
    public static partial void HashFinished(this ILogger logger, long elapsedMs);

    [LoggerMessage(EventId = 1204, Level = LogLevel.Information, Message = "Sync started (mode: {Mode})")]
    public static partial void SyncStarted(this ILogger logger, SyncMode mode);

    [LoggerMessage(
        EventId = 1205,
        Level = LogLevel.Information,
        Message = "Sync completed: succeeded {Success}, errors {Errors}, elapsed {ElapsedMs} ms")]
    public static partial void SyncFinished(this ILogger logger, int success, int errors, long elapsedMs);

    [LoggerMessage(EventId = 1206, Level = LogLevel.Warning, Message = "Failed to hash file {Path}")]
    public static partial void HashFileFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1207, Level = LogLevel.Error, Message = "Failed to write sync log")]
    public static partial void SyncLogWriteFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1208, Level = LogLevel.Information, Message = "Content comparison: \"{Path}\" (+{Added} -{Removed})")]
    public static partial void ContentCompareOpened(this ILogger logger, string path, int added, int removed);

    [LoggerMessage(EventId = 1209, Level = LogLevel.Warning, Message = "Failed to compare file contents {Path}")]
    public static partial void ContentCompareFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1210, Level = LogLevel.Information, Message = "Git folders excluded from sync: {Count}")]
    public static partial void SyncGitFoldersSkipped(this ILogger logger, int count);

    [LoggerMessage(
        EventId = 1211,
        Level = LogLevel.Information,
        Message = "Headless sync started: \"{Left}\" -> \"{Right}\" (mode: {Mode}, mirror: {Mirror})")]
    public static partial void HeadlessSyncStarted(this ILogger logger, string left, string right, SyncMode mode, bool mirror);

    [LoggerMessage(
        EventId = 1212,
        Level = LogLevel.Information,
        Message = "Headless sync completed: succeeded {Success}, errors {Errors}, mismatches {Mismatches}, elapsed {ElapsedMs} ms")]
    public static partial void HeadlessSyncFinished(this ILogger logger, int success, int errors, int mismatches, long elapsedMs);

    [LoggerMessage(EventId = 1213, Level = LogLevel.Warning, Message = "Headless sync aborted: {Reason}")]
    public static partial void HeadlessSyncAborted(this ILogger logger, string reason);

    [LoggerMessage(EventId = 1214, Level = LogLevel.Error, Message = "Headless sync failed due to an error")]
    public static partial void HeadlessSyncFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1226, Level = LogLevel.Error, Message = "Operation \"{Operation}\" failed")]
    public static partial void SyncOperationFailed(this ILogger logger, Exception exception, string operation);

    [LoggerMessage(EventId = 1227, Level = LogLevel.Information, Message = "Operation \"{Operation}\" cancelled")]
    public static partial void SyncOperationCancelled(this ILogger logger, string operation);

    [LoggerMessage(EventId = 1217, Level = LogLevel.Information, Message = "Sync verification: checked {Checked}, mismatches {Mismatches}")]
    public static partial void SyncVerified(this ILogger logger, int @checked, int mismatches);

    [LoggerMessage(EventId = 1218, Level = LogLevel.Information, Message = "Git state read: left \"{Left}\", right \"{Right}\"")]
    public static partial void GitStateRead(this ILogger logger, string left, string right);

    [LoggerMessage(EventId = 1219, Level = LogLevel.Warning, Message = "Failed to read Git state")]
    public static partial void GitStateFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 1220,
        Level = LogLevel.Information,
        Message = "Comparison exported to \"{Path}\": entries {Entries}, omitted {Omitted}")]
    public static partial void ComparisonExported(this ILogger logger, string path, int entries, int omitted);

    [LoggerMessage(EventId = 1221, Level = LogLevel.Error, Message = "Failed to export comparison to \"{Path}\"")]
    public static partial void ComparisonExportFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(
        EventId = 1222,
        Level = LogLevel.Warning,
        Message = "Comparison incomplete: failed to read {Count} directories (first: \"{First}\"); deletions in those subtrees disabled")]
    public static partial void CompareIncomplete(this ILogger logger, int count, string first);

    [LoggerMessage(
        EventId = 1223,
        Level = LogLevel.Information,
        Message = "Links skipped during comparison: {Count} (first: \"{First}\"); junctions, symlinks, and cloud placeholders are not synced")]
    public static partial void CompareLinksSkipped(this ILogger logger, int count, string first);

    [LoggerMessage(EventId = 1250, Level = LogLevel.Information, Message = "Schedule profile saved: \"{Name}\" (enabled: {Enabled})")]
    public static partial void ScheduleProfileSaved(this ILogger logger, string name, bool enabled);

    [LoggerMessage(EventId = 1251, Level = LogLevel.Information, Message = "Schedule profile removed: \"{Name}\"")]
    public static partial void ScheduleProfileRemoved(this ILogger logger, string name);

    [LoggerMessage(EventId = 1252, Level = LogLevel.Information, Message = "Schedule profile started manually: \"{Name}\"")]
    public static partial void ScheduleProfileRunNow(this ILogger logger, string name);

    [LoggerMessage(EventId = 1253, Level = LogLevel.Warning, Message = "Failed to apply Task Scheduler job for \"{Name}\": {Error}")]
    public static partial void ScheduleTaskFailed(this ILogger logger, string name, string error);

    [LoggerMessage(EventId = 1254, Level = LogLevel.Information, Message = "Schedule migrated to profile: \"{Name}\"")]
    public static partial void ScheduleProfileMigrated(this ILogger logger, string name);

    [LoggerMessage(EventId = 1255, Level = LogLevel.Information, Message = "Batch profiles created: {Count}")]
    public static partial void ScheduleBatchCreated(this ILogger logger, int count);

    [LoggerMessage(EventId = 1256, Level = LogLevel.Information, Message = "Scheduled task path reconciled: \"{Name}\" -> {Exe}")]
    public static partial void ScheduleTaskReconciled(this ILogger logger, string name, string exe);

    [LoggerMessage(EventId = 1257, Level = LogLevel.Warning, Message = "Failed to update task path for \"{Name}\": {Error}")]
    public static partial void ScheduleReconcileFailed(this ILogger logger, string name, string error);

    [LoggerMessage(EventId = 1258, Level = LogLevel.Information, Message = "Bulk schedule edit ({Action}): affected {Count}")]
    public static partial void ScheduleBulkApplied(this ILogger logger, string action, int count);

    [LoggerMessage(EventId = 1259, Level = LogLevel.Information, Message = "Bulk removed schedule profiles: {Count}")]
    public static partial void ScheduleBulkRemoved(this ILogger logger, int count);

    [LoggerMessage(EventId = 1260, Level = LogLevel.Warning, Message = "Sync log \"{Path}\" unreadable – history loaded without it")]
    public static partial void SyncLogFileUnreadable(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1261, Level = LogLevel.Warning, Message = "Failed to pair schedule profiles for \"{Source}\"")]
    public static partial void ScheduleBatchBuildFailed(this ILogger logger, Exception exception, string source);

    [LoggerMessage(EventId = 1301, Level = LogLevel.Error, Message = "Failed to open issue report form")]
    public static partial void ReportFormFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1400, Level = LogLevel.Warning, Message = "Failed to flush settings file {Path} before revealing in Explorer")]
    public static partial void SettingsFlushFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1402, Level = LogLevel.Information, Message = "Storage location changed: {Path}")]
    public static partial void StorageLocationChanged(this ILogger logger, string path);

    [LoggerMessage(EventId = 1403, Level = LogLevel.Error, Message = "Failed to change storage location: {Path}")]
    public static partial void StorageLocationChangeFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1404, Level = LogLevel.Warning, Message = "After storage migration, {Count} file(s) remained in previous location (locked by another process)")]
    public static partial void StorageSourceFilesLeft(this ILogger logger, int count);

    [LoggerMessage(EventId = 1405, Level = LogLevel.Error, Message = "Settings write failed for {Path}; changes remain in memory only")]
    public static partial void SettingsWriteFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1406, Level = LogLevel.Information, Message = "Settings section \"{Section}\" reset to default: {Restored}")]
    public static partial void SettingsSectionReset(this ILogger logger, string section, string restored);

    [LoggerMessage(EventId = 1407, Level = LogLevel.Information, Message = "Setting \"{Setting}\" reset to default value: {Default}")]
    public static partial void SettingsFieldReset(this ILogger logger, string setting, string @default);

    [LoggerMessage(EventId = 1600, Level = LogLevel.Information, Message = "Docker: snapshot loaded, {Count} categories")]
    public static partial void DockerSnapshotLoaded(this ILogger logger, int count);

    [LoggerMessage(EventId = 1601, Level = LogLevel.Warning, Message = "Docker unavailable: {Reason}")]
    public static partial void DockerUnavailable(this ILogger logger, string reason);

    [LoggerMessage(EventId = 1602, Level = LogLevel.Information, Message = "Docker: cleanup started ({Target})")]
    public static partial void DockerCleanupStarted(this ILogger logger, string target);

    [LoggerMessage(EventId = 1603, Level = LogLevel.Information, Message = "Docker: cleanup finished ({Target}): {Summary}")]
    public static partial void DockerCleanupFinished(this ILogger logger, string target, string summary);

    [LoggerMessage(EventId = 1604, Level = LogLevel.Error, Message = "Docker: cleanup failed ({Target})")]
    public static partial void DockerCleanupFailed(this ILogger logger, Exception exception, string target);

    [LoggerMessage(EventId = 1605, Level = LogLevel.Information, Message = "Docker: disk compaction started")]
    public static partial void DockerCompactStarted(this ILogger logger);

    [LoggerMessage(EventId = 1606, Level = LogLevel.Information, Message = "Docker: disk compaction finished: {Summary}")]
    public static partial void DockerCompactFinished(this ILogger logger, string summary);

    [LoggerMessage(EventId = 1607, Level = LogLevel.Error, Message = "Docker: disk compaction failed")]
    public static partial void DockerCompactFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1611, Level = LogLevel.Information, Message = "Docker: disk compaction cancelled")]
    public static partial void DockerCompactCancelled(this ILogger logger);

    [LoggerMessage(EventId = 1608, Level = LogLevel.Information, Message = "Docker: inventory loaded, {Count} items, {Groups} groups")]
    public static partial void DockerInventoryLoaded(this ILogger logger, int count, int groups);

    [LoggerMessage(EventId = 1609, Level = LogLevel.Information, Message = "Docker: object removed ({Kind} {Name})")]
    public static partial void DockerObjectRemoved(this ILogger logger, string kind, string name);

    [LoggerMessage(EventId = 1610, Level = LogLevel.Error, Message = "Docker: failed to remove object ({Kind} {Name})")]
    public static partial void DockerObjectRemoveFailed(this ILogger logger, Exception exception, string kind, string name);

    [LoggerMessage(EventId = 1700, Level = LogLevel.Information, Message = "Archive started: {Path}")]
    public static partial void ArchiveStarted(this ILogger logger, string path);

    [LoggerMessage(EventId = 1701, Level = LogLevel.Information, Message = "Archive completed: {Path} – {Summary}")]
    public static partial void ArchiveFinished(this ILogger logger, string path, string summary);

    [LoggerMessage(EventId = 1702, Level = LogLevel.Error, Message = "Archive failed: {Path}")]
    public static partial void ArchiveFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1703, Level = LogLevel.Information, Message = "Archive cancelled: {Path}")]
    public static partial void ArchiveCancelled(this ILogger logger, string path);

    [LoggerMessage(EventId = 1704, Level = LogLevel.Warning, Message = "Archive verification failed; original preserved: {Path} ({Detail})")]
    public static partial void ArchiveVerifyFailed(this ILogger logger, string path, string detail);

    [LoggerMessage(EventId = 1800, Level = LogLevel.Information, Message = "Update available: {Latest} (current {Current})")]
    public static partial void UpdateAvailable(this ILogger logger, string latest, string current);

    [LoggerMessage(EventId = 1801, Level = LogLevel.Debug, Message = "Up to date: current {Current}, latest {Latest}")]
    public static partial void UpdateUpToDate(this ILogger logger, string current, string latest);

    [LoggerMessage(EventId = 1802, Level = LogLevel.Debug, Message = "Failed to check for updates")]
    public static partial void UpdateCheckFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1803, Level = LogLevel.Information, Message = "Update downloaded: {Path}")]
    public static partial void UpdateDownloaded(this ILogger logger, string path);

    [LoggerMessage(EventId = 1804, Level = LogLevel.Warning, Message = "Failed to download update: {Url}")]
    public static partial void UpdateDownloadFailed(this ILogger logger, Exception exception, string url);

    [LoggerMessage(EventId = 1805, Level = LogLevel.Debug, Message = "Incomplete download file left behind: {Path}")]
    public static partial void UpdateTempFileLeft(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1806, Level = LogLevel.Debug, Message = "Failed to check theme pack updates at startup")]
    public static partial void ThemeUpdateCheckFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1807, Level = LogLevel.Warning, Message = "Failed to restart application after theme pack update")]
    public static partial void ThemeUpdateRestartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1808, Level = LogLevel.Warning, Message = "Failed to finalize post-update cleanup")]
    public static partial void UpdateFinalizeFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1809, Level = LogLevel.Warning, Message = "Failed to apply pending update on exit")]
    public static partial void UpdateApplyFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1810, Level = LogLevel.Warning, Message = "Failed to stop background update service on exit")]
    public static partial void UpdateBackgroundStopFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1811, Level = LogLevel.Warning, Message = "Failed to load changelog")]
    public static partial void UpdateChangelogFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1812, Level = LogLevel.Warning, Message = "Failed to restart application after staged update")]
    public static partial void UpdateFallbackRestartFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1900, Level = LogLevel.Information, Message = "Batch comparison started: {Total} pairs")]
    public static partial void OverviewCompareStarted(this ILogger logger, int total);

    [LoggerMessage(
        EventId = 1901,
        Level = LogLevel.Information,
        Message = "Batch comparison completed: compared {Compared}, failed {Failed}, skipped {Skipped}, elapsed {ElapsedMs} ms")]
    public static partial void OverviewCompareFinished(this ILogger logger, int compared, int failed, int skipped, long elapsedMs);

    [LoggerMessage(EventId = 1902, Level = LogLevel.Information, Message = "Batch comparison cancelled")]
    public static partial void OverviewCompareCancelled(this ILogger logger);

    [LoggerMessage(EventId = 1903, Level = LogLevel.Information, Message = "Batch sync started: {Total} profiles")]
    public static partial void OverviewSyncStarted(this ILogger logger, int total);

    [LoggerMessage(
        EventId = 1904,
        Level = LogLevel.Information,
        Message = "Batch sync completed: synced {Synced}, failed {Failed}, skipped {Skipped}, elapsed {ElapsedMs} ms")]
    public static partial void OverviewSyncFinished(this ILogger logger, int synced, int failed, int skipped, long elapsedMs);

    [LoggerMessage(EventId = 1905, Level = LogLevel.Information, Message = "Batch sync cancelled")]
    public static partial void OverviewSyncCancelled(this ILogger logger);

    [LoggerMessage(EventId = 1906, Level = LogLevel.Information, Message = "Profile skipped by user: {Name}")]
    public static partial void OverviewRowSkipped(this ILogger logger, string name);

    [LoggerMessage(EventId = 2000, Level = LogLevel.Information, Message = "MCP server started: {Endpoint}")]
    public static partial void McpServerStarted(this ILogger logger, string endpoint);

    [LoggerMessage(EventId = 2001, Level = LogLevel.Information, Message = "MCP server stopped")]
    public static partial void McpServerStopped(this ILogger logger);

    [LoggerMessage(EventId = 2002, Level = LogLevel.Error, Message = "MCP server failed on port {Port}")]
    public static partial void McpServerFailed(this ILogger logger, Exception exception, int port);

    [LoggerMessage(EventId = 2003, Level = LogLevel.Debug, Message = "MCP tool invoked: {Tool} ({Details})")]
    public static partial void McpToolInvoked(this ILogger logger, string tool, string details);

    [LoggerMessage(EventId = 2004, Level = LogLevel.Warning, Message = "MCP tool rejected: {Tool} ({Reason})")]
    public static partial void McpToolRejected(this ILogger logger, string tool, string reason);

    [LoggerMessage(EventId = 2005, Level = LogLevel.Information, Message = "MCP tool modifying data: {Tool} ({Details})")]
    public static partial void McpMutationRequested(this ILogger logger, string tool, string details);

    [LoggerMessage(EventId = 2006, Level = LogLevel.Warning, Message = "MCP server running in elevated administrator process: {Endpoint}")]
    public static partial void McpServerElevated(this ILogger logger, string endpoint);

    [LoggerMessage(EventId = 2007, Level = LogLevel.Warning, Message = "MCP server not started: access token not configured")]
    public static partial void McpServerTokenMissing(this ILogger logger);

    [LoggerMessage(EventId = 2008, Level = LogLevel.Warning, Message = "MCP server did not stop within {Seconds} s; continuing shutdown without it")]
    public static partial void McpServerStopTimedOut(this ILogger logger, int seconds);

    [LoggerMessage(EventId = 2009, Level = LogLevel.Error, Message = "MCP server failed to stop cleanly")]
    public static partial void McpServerStopFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 2010,
        Level = LogLevel.Debug,
        Message = "scan_directory phases: walk {WalkMs} ms, export {ExportMs} ms, serialize {JsonMs} ms, apply {ApplyMs} ms, response {JsonLength} chars")]
    public static partial void McpScanPhases(this ILogger logger, long walkMs, long exportMs, long jsonMs, long applyMs, int jsonLength);

    [LoggerMessage(EventId = 2011, Level = LogLevel.Warning, Message = "MCP request failed ({ErrorType})")]
    public static partial void McpRequestFailed(this ILogger logger, string errorType);

    [LoggerMessage(EventId = 2100, Level = LogLevel.Information, Message = "Agent CLI detected: {Path} ({Version})")]
    public static partial void AgentCliDetected(this ILogger logger, string path, string version);

    [LoggerMessage(EventId = 2101, Level = LogLevel.Information, Message = "Agent CLI \"{Backend}\" not found on machine")]
    public static partial void AgentCliMissing(this ILogger logger, string backend);

    [LoggerMessage(EventId = 2102, Level = LogLevel.Debug, Message = "Agent turn \"{Backend}\" started: {Tools} tools, resume session {Resume}")]
    public static partial void AgentTurnStarted(this ILogger logger, string backend, int tools, bool resume);

    [LoggerMessage(EventId = 2103, Level = LogLevel.Information, Message = "Agent turn completed in {ElapsedMs} ms, cost ${CostUsd}, tokens {Tokens}")]
    public static partial void AgentTurnCompleted(this ILogger logger, long elapsedMs, double? costUsd, long? tokens);

    [LoggerMessage(EventId = 2104, Level = LogLevel.Error, Message = "Agent turn failed: {Reason}")]
    public static partial void AgentTurnFailed(this ILogger logger, Exception? exception, string reason);

    [LoggerMessage(EventId = 2105, Level = LogLevel.Information, Message = "Agent turn cancelled by user")]
    public static partial void AgentTurnCancelled(this ILogger logger);

    [LoggerMessage(EventId = 2106, Level = LogLevel.Debug, Message = "Agent invoked tool: {Tool}")]
    public static partial void AgentToolInvoked(this ILogger logger, string tool);

    [LoggerMessage(EventId = 2107, Level = LogLevel.Information, Message = "User granted consent to send data to agent")]
    public static partial void AgentConsentGranted(this ILogger logger);

    [LoggerMessage(EventId = 2108, Level = LogLevel.Information, Message = "Agent turn granted mutation tools: {Tools}")]
    public static partial void AgentMutationsGranted(this ILogger logger, string tools);

    [LoggerMessage(EventId = 2111, Level = LogLevel.Information, Message = "Agent backend switched to \"{Backend}\"")]
    public static partial void AgentBackendChanged(this ILogger logger, string backend);

    [LoggerMessage(EventId = 2112, Level = LogLevel.Warning, Message = "Agent CLI detection failed for \"{Backend}\"")]
    public static partial void AgentCliDetectionFailed(this ILogger logger, Exception exception, string backend);

    [LoggerMessage(EventId = 2114, Level = LogLevel.Information, Message = "Model catalog for \"{Backend}\" refreshed: {Count}")]
    public static partial void AgentModelsLoaded(this ILogger logger, string backend, int count);

    [LoggerMessage(EventId = 2115, Level = LogLevel.Warning, Message = "Failed to fetch models list for \"{Backend}\"")]
    public static partial void AgentModelsFailed(this ILogger logger, Exception exception, string backend);

    [LoggerMessage(EventId = 2116, Level = LogLevel.Debug, Message = "Agent question prefilled from page: {Question}")]
    public static partial void AgentQuestionPrefilled(this ILogger logger, string question);

    [LoggerMessage(EventId = 2117, Level = LogLevel.Debug, Message = "Chat history loaded: {Count} conversations")]
    public static partial void ChatHistoryLoaded(this ILogger logger, int count);

    [LoggerMessage(EventId = 2118, Level = LogLevel.Warning, Message = "Failed to read chat history \"{Path}\" – starting with clean history")]
    public static partial void ChatHistoryReadFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 2119, Level = LogLevel.Warning, Message = "Failed to save chat history \"{Path}\"")]
    public static partial void ChatHistoryWriteFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 2120, Level = LogLevel.Information, Message = "Saved CLI session could not be resumed – next turn will start fresh")]
    public static partial void ChatRestoredSessionDropped(this ILogger logger);

    [LoggerMessage(EventId = 2121, Level = LogLevel.Information, Message = "Chat history cleared: removed {Count} conversations")]
    public static partial void ChatHistoryCleared(this ILogger logger, int count);

    [LoggerMessage(EventId = 2122, Level = LogLevel.Debug, Message = "Agent turn transcript writing to \"{Path}\"")]
    public static partial void AgentTranscriptStarted(this ILogger logger, string path);

    [LoggerMessage(EventId = 2123, Level = LogLevel.Warning, Message = "Agent turn transcript \"{Path}\" could not be written")]
    public static partial void AgentTranscriptFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 2125, Level = LogLevel.Information, Message = "Conversation rewound to prompt: removed {Count} messages, CLI session reset")]
    public static partial void ChatRewound(this ILogger logger, int count);

    [LoggerMessage(EventId = 2126, Level = LogLevel.Debug, Message = "Navigation to page \"{Page}\" deferred until agent turn completes")]
    public static partial void AgentNavigationDeferred(this ILogger logger, string page);

    [LoggerMessage(EventId = 2200, Level = LogLevel.Information, Message = "Capture saved: {Path} ({Width}x{Height})")]
    public static partial void ViewCaptured(this ILogger logger, string path, int width, int height);

    [LoggerMessage(EventId = 2201, Level = LogLevel.Warning, Message = "Capture \"{Path}\" failed to save")]
    public static partial void ViewCaptureFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 2202, Level = LogLevel.Information, Message = "Gallery: {Cases} pages x {Themes} themes in \"{Directory}\"")]
    public static partial void GalleryStarted(this ILogger logger, int cases, int themes, string directory);

    [LoggerMessage(EventId = 2203, Level = LogLevel.Information, Message = "Gallery completed: {Frames} frames, {Skipped} skipped, elapsed {ElapsedMs} ms")]
    public static partial void GalleryFinished(this ILogger logger, int frames, int skipped, long elapsedMs);

    [LoggerMessage(EventId = 2204, Level = LogLevel.Warning, Message = "Gallery: frame \"{Case}\" failed to capture")]
    public static partial void GalleryCaseFailed(this ILogger logger, Exception exception, string @case);

    [LoggerMessage(EventId = 2205, Level = LogLevel.Information, Message = "Gallery: state \"{State}\" not capturable for {Cases} cases")]
    public static partial void GalleryStateSkipped(this ILogger logger, string state, int cases);

    [LoggerMessage(EventId = 2302, Level = LogLevel.Information, Message = "Machine: {Profile}")]
    public static partial void MachineProfileCaptured(this ILogger logger, string profile);

    [LoggerMessage(EventId = 2303, Level = LogLevel.Information, Message = "Diagnostics session {SessionId}: process {ProcessId}, build {BuildVersion}")]
    public static partial void DiagnosticsSessionStarted(this ILogger logger, string sessionId, int processId, string buildVersion);

    [LoggerMessage(EventId = 2400, Level = LogLevel.Information, Message = "Cleanup started: {Targets} targets, expected {PlannedBytes} B")]
    public static partial void CleanupRunStarted(this ILogger logger, int targets, long plannedBytes);

    [LoggerMessage(EventId = 2401, Level = LogLevel.Information, Message = "Cleanup finished: deleted {Deleted}, freed {FreedBytes} B, skipped {Skipped}")]
    public static partial void CleanupRunFinished(this ILogger logger, int deleted, long freedBytes, int skipped);

    [LoggerMessage(EventId = 2402, Level = LogLevel.Error, Message = "Cleanup aborted due to error")]
    public static partial void CleanupRunFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2403, Level = LogLevel.Information, Message = "Cleanup cancelled: deleted {Deleted}, freed {FreedBytes} B")]
    public static partial void CleanupRunCancelled(this ILogger logger, int deleted, long freedBytes);

    [LoggerMessage(EventId = 2404, Level = LogLevel.Warning, Message = "Cleanup: failed to measure target \"{TargetId}\"")]
    public static partial void CleanupMeasureFailed(this ILogger logger, Exception exception, string targetId);

    [LoggerMessage(EventId = 2405, Level = LogLevel.Information, Message = "Cleanup: agent requested confirmation, {Targets} targets, expected {PlannedBytes} B")]
    public static partial void CleanupRunRequested(this ILogger logger, int targets, long plannedBytes);

    [LoggerMessage(EventId = 2406, Level = LogLevel.Warning, Message = "Cleanup: agent request declined ({Consent})")]
    public static partial void CleanupRunDeclined(this ILogger logger, string consent);

    [LoggerMessage(EventId = 2407, Level = LogLevel.Error, Message = "NuGet cleanup failed")]
    public static partial void DeveloperCleanupFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2408, Level = LogLevel.Information, Message = "NuGet cleanup finished: deleted {Deleted} files, {Bytes} B data, skipped {Skipped}, cancelled {Cancelled}")]
    public static partial void DeveloperCleanupFinished(this ILogger logger, int deleted, long bytes, int skipped, bool cancelled);

    [LoggerMessage(EventId = 2409, Level = LogLevel.Error, Message = "Project cleanup failed")]
    public static partial void ProjectCleanupFailed(this ILogger logger, Exception exception);

    [LoggerMessage(
        EventId = 2410,
        Level = LogLevel.Information,
        Message = "Project cleanup finished: recycled {Deleted} files, {Bytes} B data, skipped {Skipped}, cancelled {Cancelled}")]
    public static partial void ProjectCleanupFinished(this ILogger logger, int deleted, long bytes, int skipped, bool cancelled);

    [LoggerMessage(EventId = 2411, Level = LogLevel.Error, Message = "Workload cleanup check failed")]
    public static partial void WorkloadCleanupFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2412, Level = LogLevel.Information, Message = "Workload cleanup finished: outcome {Outcome}, exit code {ExitCode}, log {LogPath}")]
    public static partial void WorkloadCleanupFinished(this ILogger logger, string outcome, int? exitCode, string logPath);

    [LoggerMessage(EventId = 2413, Level = LogLevel.Error, Message = "dotnet clean failed")]
    public static partial void DotNetCleanFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 2414, Level = LogLevel.Information, Message = "dotnet clean finished: outcome {Outcome}, exit code {ExitCode}, log {LogPath}")]
    public static partial void DotNetCleanFinished(this ILogger logger, string outcome, int? exitCode, string logPath);

    [LoggerMessage(EventId = 1450, Level = LogLevel.Information, Message = "Automatic updates are unavailable for this build; background checks are disabled")]
    public static partial void UpdateBackgroundUnsupported(this ILogger logger);

    [LoggerMessage(EventId = 1451, Level = LogLevel.Debug, Message = "The background update check token was already disposed")]
    public static partial void UpdateBackgroundTokenDisposed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1452, Level = LogLevel.Debug, Message = "The background update check loop stopped")]
    public static partial void UpdateBackgroundLoopStopped(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1453, Level = LogLevel.Debug, Message = "Update check skipped while the first-run card is open")]
    public static partial void UpdateBackgroundWelcome(this ILogger logger);

    [LoggerMessage(EventId = 1454, Level = LogLevel.Debug, Message = "Automatic update checks are disabled in settings")]
    public static partial void UpdateBackgroundDisabled(this ILogger logger);

    [LoggerMessage(EventId = 1455, Level = LogLevel.Debug, Message = "Update check skipped: build {Kind} cannot update now")]
    public static partial void UpdateBackgroundUnavailable(this ILogger logger, KeepShell.Updates.UpdateKind kind);

    [LoggerMessage(EventId = 1456, Level = LogLevel.Debug, Message = "The background update check was cancelled")]
    public static partial void UpdateBackgroundCancelled(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1457, Level = LogLevel.Error, Message = "The background update check stopped on error")]
    public static partial void UpdateBackgroundFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1458, Level = LogLevel.Debug, Message = "The update download cancellation token was already disposed")]
    public static partial void UpdateDownloadTokenDisposed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1459, Level = LogLevel.Debug, Message = "The update download token was already disposed before cancellation")]
    public static partial void UpdateDownloadCancelTokenDisposed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1460, Level = LogLevel.Debug, Message = "The update download token was already disposed before the view model was closed")]
    public static partial void UpdateDownloadClosingTokenDisposed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1470, Level = LogLevel.Information, Message = "Restarting as administrator according to startup settings")]
    public static partial void AppRestartingElevated(this ILogger logger);

    [LoggerMessage(EventId = 1471, Level = LogLevel.Information, Message = AppInfo.SessionStartMarker + "...")]
    public static partial void AppSessionStarted(this ILogger logger);

    [LoggerMessage(EventId = 1472, Level = LogLevel.Critical, Message = "SpaceSnoop.Wpf failed to start")]
    public static partial void AppStartupFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1473, Level = LogLevel.Error, Message = "Could not reconnect the user's network drives in the administrator session")]
    public static partial void AppDriveRestoreFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1474, Level = LogLevel.Information, Message = "Started with administrator rights: {Elevated}")]
    public static partial void AppElevationState(this ILogger logger, bool elevated);

    [LoggerMessage(EventId = 1475, Level = LogLevel.Information, Message = "The user declined elevation at startup; continuing without administrator rights")]
    public static partial void AppElevationDeclined(this ILogger logger);

    [LoggerMessage(EventId = 1476, Level = LogLevel.Information, Message = "First run: showed the welcome card in place of the administrator prompt")]
    public static partial void AppElevationWelcome(this ILogger logger);

    [LoggerMessage(EventId = 1477, Level = LogLevel.Information, Message = "The warning about starting without administrator rights is disabled in settings")]
    public static partial void AppElevationPromptDisabled(this ILogger logger);

    [LoggerMessage(EventId = 1478, Level = LogLevel.Error, Message = "Could not show the administrator prompt")]
    public static partial void AppElevationPromptFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1479, Level = LogLevel.Critical, Message = "Could not render the gallery")]
    public static partial void AppGalleryFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1480, Level = LogLevel.Critical, Message = "Scheduled sync failed to start")]
    public static partial void AppScheduledSyncFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1481, Level = LogLevel.Critical, Message = "Unhandled application domain exception")]
    public static partial void AppUnhandledDomainException(this ILogger logger, Exception? exception);

    [LoggerMessage(EventId = 1482, Level = LogLevel.Error, Message = "Unhandled UI thread exception")]
    public static partial void AppUnhandledUiException(this ILogger logger, Exception exception);
}
