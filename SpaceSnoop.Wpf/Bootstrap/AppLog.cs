using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace SpaceSnoop.Wpf.Bootstrap;

internal static partial class AppLog
{
    private static readonly FrozenSet<int> EventIds = FrozenSet.Create(
        1000, 1001, 1002, 1003, 1004, 1005, 1006, 1050, 1051, 1052, 1053, 1007, 1008, 1009, 1010, 1011, 1012, 1013, 1023, 1014, 1015, 1016, 1018, 1022, 1019, 1020, 1021, 1017, 1228, 1100, 1101, 1102, 1103, 1104, 1105, 1106, 1107, 1108, 1200, 1201, 1202, 1203, 1204, 1205, 1206, 1207, 1208, 1209, 1210, 1211, 1212, 1213, 1214, 1226, 1227, 1217, 1218, 1219, 1220, 1221, 1222, 1223, 1250, 1251, 1252, 1253, 1254, 1255, 1256, 1257, 1258, 1259, 1260, 1261, 1301, 1400, 1402, 1403, 1404, 1405, 1406, 1407, 1600, 1601, 1602, 1603, 1604, 1605, 1606, 1607, 1611, 1608, 1609, 1610, 1700, 1701, 1702, 1703, 1704, 1800, 1801, 1802, 1803, 1804, 1805, 1806, 1807, 1808, 1809, 1810, 1811, 1812, 1900, 1901, 1902, 1903, 1904, 1905, 1906, 2000, 2001, 2002, 2003, 2004, 2005, 2006, 2007, 2008, 2009, 2010, 2100, 2101, 2102, 2103, 2104, 2105, 2106, 2107, 2108, 2111, 2112, 2114, 2115, 2116, 2117, 2118, 2119, 2120, 2121, 2122, 2123, 2125, 2126, 2200, 2201, 2202, 2203, 2204, 2205, 2302, 2303, 2304, 2305, 2400, 2401, 2402, 2403, 2404, 2405, 2406, 2407, 2408, 2409, 2410, 2411, 2412, 2413, 2414, 2306, 2307, 2308, 2500, 2501, 2502, 2503, 2504, 2505, 2506, 2507, 2508, 2509, 2510, 2511, 2512, 2513, 2514, 2515, 2516, 2517, 2518, 2519, 2520, 2521, 2522, 2523, 2524, 2525);

    private static readonly Lazy<ILogger> StaticFallbackLogger = new(
        static () => new Serilog.Extensions.Logging.SerilogLoggerProvider(null, false).CreateLogger("SpaceSnoop.Wpf"));

    public static ILogger StaticLogger => StaticFallbackLogger.Value;

    public static void ScanStarted(this ILogger logger, string path, bool multithreaded, int parallelism)
        => Write(logger, LogLevel.Information, 1000, nameof(ScanStarted), null, path, multithreaded, parallelism);

    public static void ScanCompleted(this ILogger logger, string path, string sizeText, int files, int directories, long elapsedMs)
        => Write(logger, LogLevel.Information, 1001, nameof(ScanCompleted), null, path, sizeText, files, directories, elapsedMs);

    public static void ScanCancelled(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1002, nameof(ScanCancelled), null, path);

    public static void ScanFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Error, 1003, nameof(ScanFailed), exception, path);

    public static void NothingMarkedForDeletion(this ILogger logger)
        => Write(logger, LogLevel.Debug, 1004, nameof(NothingMarkedForDeletion), null);

    public static void DeletionRequested(this ILogger logger, int count, bool permanent)
        => Write(logger, LogLevel.Information, 1005, nameof(DeletionRequested), null, count, permanent);

    public static void DeletionResultApplied(this ILogger logger, int count)
        => Write(logger, LogLevel.Debug, 1006, nameof(DeletionResultApplied), null, count);

    public static void DuplicateSearchStarted(this ILogger logger, string path, long minSize)
        => Write(logger, LogLevel.Information, 1050, nameof(DuplicateSearchStarted), null, path, minSize);

    public static void DuplicateSearchFinished(this ILogger logger, int groups, long reclaimableBytes, int examined)
        => Write(logger, LogLevel.Information, 1051, nameof(DuplicateSearchFinished), null, groups, reclaimableBytes, examined);

    public static void DuplicateSearchCancelled(this ILogger logger)
        => Write(logger, LogLevel.Information, 1052, nameof(DuplicateSearchCancelled), null);

    public static void DuplicateSearchFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 1053, nameof(DuplicateSearchFailed), exception);

    public static void DriveSizesFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1007, nameof(DriveSizesFailed), exception);

    public static void ScanMediaLimited(this ILogger logger, string path, int requested)
        => Write(logger, LogLevel.Information, 1008, nameof(ScanMediaLimited), null, path, requested);

    public static void ScanPhases(this ILogger logger, long walkMs, long applyMs)
        => Write(logger, LogLevel.Debug, 1009, nameof(ScanPhases), null, walkMs, applyMs);

    public static void MftUnavailable(this ILogger logger, string path, MftAvailability availability)
        => Write(logger, LogLevel.Information, 1010, nameof(MftUnavailable), null, path, availability);

    public static void MftFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1011, nameof(MftFailed), exception, path);

    public static void MftScanIncomplete(this ILogger logger, string path, long dropped, long droppedBytes, long partial, long unknownSize, string report)
        => Write(logger, LogLevel.Warning, 1012, nameof(MftScanIncomplete), null, path, dropped, droppedBytes, partial, unknownSize, report);

    public static void MftSkippedForSubdirectory(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1013, nameof(MftSkippedForSubdirectory), null, path);

    public static void MftRawDiskFallback(this ILogger logger, string path, string reason)
        => Write(logger, LogLevel.Warning, 1023, nameof(MftRawDiskFallback), null, path, reason);

    public static void ScanPreviousReleased(this ILogger logger, string path, long collectMs)
        => Write(logger, LogLevel.Information, 1014, nameof(ScanPreviousReleased), null, path, collectMs);

    public static void ScanPreviousKeptForMarks(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1015, nameof(ScanPreviousKeptForMarks), null, path);

    public static void ScanMemoryReturned(this ILogger logger, long elapsedMs, long heapBytes, long committedBytes)
        => Write(logger, LogLevel.Debug, 1016, nameof(ScanMemoryReturned), null, elapsedMs, heapBytes, committedBytes);

    public static void ScanMemoryReturnSkipped(this ILogger logger, long loadBytes, long thresholdBytes)
        => Write(logger, LogLevel.Debug, 1018, nameof(ScanMemoryReturnSkipped), null, loadBytes, thresholdBytes);

    public static void ScanMftMemoryReclaimRequested(this ILogger logger, long elapsedMs, long heapBytes, long committedBytes)
        => Write(logger, LogLevel.Debug, 1022, nameof(ScanMftMemoryReclaimRequested), null, elapsedMs, heapBytes, committedBytes);

    public static void ScanExportCompleted(this ILogger logger, string path, int files, int directories)
        => Write(logger, LogLevel.Information, 1019, nameof(ScanExportCompleted), null, path, files, directories);

    public static void ScanExportFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Error, 1020, nameof(ScanExportFailed), exception, path);

    public static void ScanExportTemporaryFileCleanupFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1021, nameof(ScanExportTemporaryFileCleanupFailed), exception, path);

    public static void ScanDirectoriesUnread(this ILogger logger, string path, long count, bool elevated)
        => Write(logger, LogLevel.Warning, 1017, nameof(ScanDirectoriesUnread), null, path, count, elevated);

    public static void ScanRootLinkRejected(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1228, nameof(ScanRootLinkRejected), null, path);

    public static void DeletionStarted(this ILogger logger, string run, int count, string bytesText, bool permanent)
        => Write(logger, LogLevel.Information, 1100, nameof(DeletionStarted), null, run, count, bytesText, permanent);

    public static void DeleteItemFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1101, nameof(DeleteItemFailed), exception, path);

    public static void DeleteItemMissing(this ILogger logger, string path)
        => Write(logger, LogLevel.Warning, 1102, nameof(DeleteItemMissing), null, path);

    public static void DeletionFinished(this ILogger logger, string run, bool cancelled, int deleted, int failed, string freedText)
        => Write(logger, LogLevel.Information, 1103, nameof(DeletionFinished), null, run, cancelled, deleted, failed, freedText);

    public static void DeletionLogWriteFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1104, nameof(DeletionLogWriteFailed), exception, path);

    public static void DeleteChunkStarted(this ILogger logger, string run, int ordinal, int total, string range)
        => Write(logger, LogLevel.Debug, 1105, nameof(DeleteChunkStarted), null, run, ordinal, total, range);

    public static void DeleteChunkFinished(this ILogger logger, string run, int ordinal, int total, string range, long elapsedMs, bool retried)
        => Write(logger, LogLevel.Debug, 1106, nameof(DeleteChunkFinished), null, run, ordinal, total, range, elapsedMs, retried);

    public static void DeleteChunkSlow(this ILogger logger, string run, int ordinal, int total, string range, long elapsedMs, int thresholdMs)
        => Write(logger, LogLevel.Warning, 1107, nameof(DeleteChunkSlow), null, run, ordinal, total, range, elapsedMs, thresholdMs);

    public static void DeletionFailed(this ILogger logger, Exception exception, string run, int processed, int count)
        => Write(logger, LogLevel.Error, 1108, nameof(DeletionFailed), exception, run, processed, count);

    public static void CompareStarted(this ILogger logger, string left, string right)
        => Write(logger, LogLevel.Information, 1200, nameof(CompareStarted), null, left, right);

    public static void CompareFinished(this ILogger logger, int total, long elapsedMs)
        => Write(logger, LogLevel.Information, 1201, nameof(CompareFinished), null, total, elapsedMs);

    public static void HashStarted(this ILogger logger)
        => Write(logger, LogLevel.Information, 1202, nameof(HashStarted), null);

    public static void HashFinished(this ILogger logger, long elapsedMs)
        => Write(logger, LogLevel.Information, 1203, nameof(HashFinished), null, elapsedMs);

    public static void SyncStarted(this ILogger logger, SyncMode mode)
        => Write(logger, LogLevel.Information, 1204, nameof(SyncStarted), null, mode);

    public static void SyncFinished(this ILogger logger, int success, int errors, long elapsedMs)
        => Write(logger, LogLevel.Information, 1205, nameof(SyncFinished), null, success, errors, elapsedMs);

    public static void HashFileFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1206, nameof(HashFileFailed), exception, path);

    public static void SyncLogWriteFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 1207, nameof(SyncLogWriteFailed), exception);

    public static void ContentCompareOpened(this ILogger logger, string path, int added, int removed)
        => Write(logger, LogLevel.Information, 1208, nameof(ContentCompareOpened), null, path, added, removed);

    public static void ContentCompareFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1209, nameof(ContentCompareFailed), exception, path);

    public static void SyncGitFoldersSkipped(this ILogger logger, int count)
        => Write(logger, LogLevel.Information, 1210, nameof(SyncGitFoldersSkipped), null, count);

    public static void HeadlessSyncStarted(this ILogger logger, string left, string right, SyncMode mode, bool mirror)
        => Write(logger, LogLevel.Information, 1211, nameof(HeadlessSyncStarted), null, left, right, mode, mirror);

    public static void HeadlessSyncFinished(this ILogger logger, int success, int errors, int mismatches, long elapsedMs)
        => Write(logger, LogLevel.Information, 1212, nameof(HeadlessSyncFinished), null, success, errors, mismatches, elapsedMs);

    public static void HeadlessSyncAborted(this ILogger logger, string reason)
        => Write(logger, LogLevel.Warning, 1213, nameof(HeadlessSyncAborted), null, reason);

    public static void HeadlessSyncFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 1214, nameof(HeadlessSyncFailed), exception);

    public static void SyncOperationFailed(this ILogger logger, Exception exception, string operation)
        => Write(logger, LogLevel.Error, 1226, nameof(SyncOperationFailed), exception, operation);

    public static void SyncOperationCancelled(this ILogger logger, string operation)
        => Write(logger, LogLevel.Information, 1227, nameof(SyncOperationCancelled), null, operation);

    public static void SyncVerified(this ILogger logger, int @checked, int mismatches)
        => Write(logger, LogLevel.Information, 1217, nameof(SyncVerified), null, @checked, mismatches);

    public static void GitStateRead(this ILogger logger, string left, string right)
        => Write(logger, LogLevel.Information, 1218, nameof(GitStateRead), null, left, right);

    public static void GitStateFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1219, nameof(GitStateFailed), exception);

    public static void ComparisonExported(this ILogger logger, string path, int entries, int omitted)
        => Write(logger, LogLevel.Information, 1220, nameof(ComparisonExported), null, path, entries, omitted);

    public static void ComparisonExportFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Error, 1221, nameof(ComparisonExportFailed), exception, path);

    public static void CompareIncomplete(this ILogger logger, int count, string first)
        => Write(logger, LogLevel.Warning, 1222, nameof(CompareIncomplete), null, count, first);

    public static void CompareLinksSkipped(this ILogger logger, int count, string first)
        => Write(logger, LogLevel.Information, 1223, nameof(CompareLinksSkipped), null, count, first);

    public static void ScheduleProfileSaved(this ILogger logger, string name, bool enabled)
        => Write(logger, LogLevel.Information, 1250, nameof(ScheduleProfileSaved), null, name, enabled);

    public static void ScheduleProfileRemoved(this ILogger logger, string name)
        => Write(logger, LogLevel.Information, 1251, nameof(ScheduleProfileRemoved), null, name);

    public static void ScheduleProfileRunNow(this ILogger logger, string name)
        => Write(logger, LogLevel.Information, 1252, nameof(ScheduleProfileRunNow), null, name);

    public static void ScheduleTaskFailed(this ILogger logger, string name, string error)
        => Write(logger, LogLevel.Warning, 1253, nameof(ScheduleTaskFailed), null, name, error);

    public static void ScheduleProfileMigrated(this ILogger logger, string name)
        => Write(logger, LogLevel.Information, 1254, nameof(ScheduleProfileMigrated), null, name);

    public static void ScheduleBatchCreated(this ILogger logger, int count)
        => Write(logger, LogLevel.Information, 1255, nameof(ScheduleBatchCreated), null, count);

    public static void ScheduleTaskReconciled(this ILogger logger, string name, string exe)
        => Write(logger, LogLevel.Information, 1256, nameof(ScheduleTaskReconciled), null, name, exe);

    public static void ScheduleReconcileFailed(this ILogger logger, string name, string error)
        => Write(logger, LogLevel.Warning, 1257, nameof(ScheduleReconcileFailed), null, name, error);

    public static void ScheduleBulkApplied(this ILogger logger, string action, int count)
        => Write(logger, LogLevel.Information, 1258, nameof(ScheduleBulkApplied), null, action, count);

    public static void ScheduleBulkRemoved(this ILogger logger, int count)
        => Write(logger, LogLevel.Information, 1259, nameof(ScheduleBulkRemoved), null, count);

    public static void SyncLogFileUnreadable(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1260, nameof(SyncLogFileUnreadable), exception, path);

    public static void ScheduleBatchBuildFailed(this ILogger logger, Exception exception, string source)
        => Write(logger, LogLevel.Warning, 1261, nameof(ScheduleBatchBuildFailed), exception, source);

    public static void ReportFormFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 1301, nameof(ReportFormFailed), exception);

    public static void SettingsFlushFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1400, nameof(SettingsFlushFailed), exception, path);

    public static void StorageLocationChanged(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1402, nameof(StorageLocationChanged), null, path);

    public static void StorageLocationChangeFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Error, 1403, nameof(StorageLocationChangeFailed), exception, path);

    public static void StorageSourceFilesLeft(this ILogger logger, int count)
        => Write(logger, LogLevel.Warning, 1404, nameof(StorageSourceFilesLeft), null, count);

    public static void SettingsWriteFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Error, 1405, nameof(SettingsWriteFailed), exception, path);

    public static void SettingsSectionReset(this ILogger logger, string section, string restored)
        => Write(logger, LogLevel.Information, 1406, nameof(SettingsSectionReset), null, section, restored);

    public static void SettingsFieldReset(this ILogger logger, string setting, string @default)
        => Write(logger, LogLevel.Information, 1407, nameof(SettingsFieldReset), null, setting, @default);

    public static void DockerSnapshotLoaded(this ILogger logger, int count)
        => Write(logger, LogLevel.Information, 1600, nameof(DockerSnapshotLoaded), null, count);

    public static void DockerUnavailable(this ILogger logger, string reason)
        => Write(logger, LogLevel.Warning, 1601, nameof(DockerUnavailable), null, reason);

    public static void DockerCleanupStarted(this ILogger logger, string target)
        => Write(logger, LogLevel.Information, 1602, nameof(DockerCleanupStarted), null, target);

    public static void DockerCleanupFinished(this ILogger logger, string target, string summary)
        => Write(logger, LogLevel.Information, 1603, nameof(DockerCleanupFinished), null, target, summary);

    public static void DockerCleanupFailed(this ILogger logger, Exception exception, string target)
        => Write(logger, LogLevel.Error, 1604, nameof(DockerCleanupFailed), exception, target);

    public static void DockerCompactStarted(this ILogger logger)
        => Write(logger, LogLevel.Information, 1605, nameof(DockerCompactStarted), null);

    public static void DockerCompactFinished(this ILogger logger, string summary)
        => Write(logger, LogLevel.Information, 1606, nameof(DockerCompactFinished), null, summary);

    public static void DockerCompactFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 1607, nameof(DockerCompactFailed), exception);

    public static void DockerCompactCancelled(this ILogger logger)
        => Write(logger, LogLevel.Information, 1611, nameof(DockerCompactCancelled), null);

    public static void DockerInventoryLoaded(this ILogger logger, int count, int groups)
        => Write(logger, LogLevel.Information, 1608, nameof(DockerInventoryLoaded), null, count, groups);

    public static void DockerObjectRemoved(this ILogger logger, string kind, string name)
        => Write(logger, LogLevel.Information, 1609, nameof(DockerObjectRemoved), null, kind, name);

    public static void DockerObjectRemoveFailed(this ILogger logger, Exception exception, string kind, string name)
        => Write(logger, LogLevel.Error, 1610, nameof(DockerObjectRemoveFailed), exception, kind, name);

    public static void ArchiveStarted(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1700, nameof(ArchiveStarted), null, path);

    public static void ArchiveFinished(this ILogger logger, string path, string summary)
        => Write(logger, LogLevel.Information, 1701, nameof(ArchiveFinished), null, path, summary);

    public static void ArchiveFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Error, 1702, nameof(ArchiveFailed), exception, path);

    public static void ArchiveCancelled(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1703, nameof(ArchiveCancelled), null, path);

    public static void ArchiveVerifyFailed(this ILogger logger, string path, string detail)
        => Write(logger, LogLevel.Warning, 1704, nameof(ArchiveVerifyFailed), null, path, detail);

    public static void UpdateAvailable(this ILogger logger, string latest, string current)
        => Write(logger, LogLevel.Information, 1800, nameof(UpdateAvailable), null, latest, current);

    public static void UpdateUpToDate(this ILogger logger, string current, string latest)
        => Write(logger, LogLevel.Debug, 1801, nameof(UpdateUpToDate), null, current, latest);

    public static void UpdateCheckFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 1802, nameof(UpdateCheckFailed), exception);

    public static void UpdateDownloaded(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1803, nameof(UpdateDownloaded), null, path);

    public static void UpdateDownloadFailed(this ILogger logger, Exception exception, string url)
        => Write(logger, LogLevel.Warning, 1804, nameof(UpdateDownloadFailed), exception, url);

    public static void UpdateTempFileLeft(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Debug, 1805, nameof(UpdateTempFileLeft), exception, path);

    public static void ThemeUpdateCheckFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 1806, nameof(ThemeUpdateCheckFailed), exception);

    public static void ThemeUpdateRestartFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1807, nameof(ThemeUpdateRestartFailed), exception);

    public static void UpdateFinalizeFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1808, nameof(UpdateFinalizeFailed), exception);

    public static void UpdateApplyFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1809, nameof(UpdateApplyFailed), exception);

    public static void UpdateBackgroundStopFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1810, nameof(UpdateBackgroundStopFailed), exception);

    public static void UpdateChangelogFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1811, nameof(UpdateChangelogFailed), exception);

    public static void UpdateFallbackRestartFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1812, nameof(UpdateFallbackRestartFailed), exception);

    public static void OverviewCompareStarted(this ILogger logger, int total)
        => Write(logger, LogLevel.Information, 1900, nameof(OverviewCompareStarted), null, total);

    public static void OverviewCompareFinished(this ILogger logger, int compared, int failed, int skipped, long elapsedMs)
        => Write(logger, LogLevel.Information, 1901, nameof(OverviewCompareFinished), null, compared, failed, skipped, elapsedMs);

    public static void OverviewCompareCancelled(this ILogger logger)
        => Write(logger, LogLevel.Information, 1902, nameof(OverviewCompareCancelled), null);

    public static void OverviewSyncStarted(this ILogger logger, int total)
        => Write(logger, LogLevel.Information, 1903, nameof(OverviewSyncStarted), null, total);

    public static void OverviewSyncFinished(this ILogger logger, int synced, int failed, int skipped, long elapsedMs)
        => Write(logger, LogLevel.Information, 1904, nameof(OverviewSyncFinished), null, synced, failed, skipped, elapsedMs);

    public static void OverviewSyncCancelled(this ILogger logger)
        => Write(logger, LogLevel.Information, 1905, nameof(OverviewSyncCancelled), null);

    public static void OverviewRowSkipped(this ILogger logger, string name)
        => Write(logger, LogLevel.Information, 1906, nameof(OverviewRowSkipped), null, name);

    public static void McpServerStarted(this ILogger logger, string endpoint)
        => Write(logger, LogLevel.Information, 2000, nameof(McpServerStarted), null, endpoint);

    public static void McpServerStopped(this ILogger logger)
        => Write(logger, LogLevel.Information, 2001, nameof(McpServerStopped), null);

    public static void McpServerFailed(this ILogger logger, Exception exception, int port)
        => Write(logger, LogLevel.Error, 2002, nameof(McpServerFailed), exception, port);

    public static void McpToolInvoked(this ILogger logger, string tool, string details)
        => Write(logger, LogLevel.Debug, 2003, nameof(McpToolInvoked), null, tool, details);

    public static void McpToolRejected(this ILogger logger, string tool, string reason)
        => Write(logger, LogLevel.Warning, 2004, nameof(McpToolRejected), null, tool, reason);

    public static void McpMutationRequested(this ILogger logger, string tool, string details)
        => Write(logger, LogLevel.Information, 2005, nameof(McpMutationRequested), null, tool, details);

    public static void McpServerElevated(this ILogger logger, string endpoint)
        => Write(logger, LogLevel.Warning, 2006, nameof(McpServerElevated), null, endpoint);

    public static void McpServerTokenMissing(this ILogger logger)
        => Write(logger, LogLevel.Warning, 2007, nameof(McpServerTokenMissing), null);

    public static void McpServerStopTimedOut(this ILogger logger, int seconds)
        => Write(logger, LogLevel.Warning, 2008, nameof(McpServerStopTimedOut), null, seconds);

    public static void McpServerStopFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2009, nameof(McpServerStopFailed), exception);

    public static void McpScanPhases(this ILogger logger, long walkMs, long exportMs, long jsonMs, long applyMs, int jsonLength)
        => Write(logger, LogLevel.Debug, 2010, nameof(McpScanPhases), null, walkMs, exportMs, jsonMs, applyMs, jsonLength);

    public static void AgentCliDetected(this ILogger logger, string path, string version)
        => Write(logger, LogLevel.Information, 2100, nameof(AgentCliDetected), null, path, version);

    public static void AgentCliMissing(this ILogger logger, string backend)
        => Write(logger, LogLevel.Information, 2101, nameof(AgentCliMissing), null, backend);

    public static void AgentTurnStarted(this ILogger logger, string backend, int tools, bool resume)
        => Write(logger, LogLevel.Debug, 2102, nameof(AgentTurnStarted), null, backend, tools, resume);

    public static void AgentTurnCompleted(this ILogger logger, long elapsedMs, double? costUsd, long? tokens)
        => Write(logger, LogLevel.Information, 2103, nameof(AgentTurnCompleted), null, elapsedMs, costUsd, tokens);

    public static void AgentTurnFailed(this ILogger logger, Exception? exception, string reason)
        => Write(logger, LogLevel.Error, 2104, nameof(AgentTurnFailed), exception, reason);

    public static void AgentTurnCancelled(this ILogger logger)
        => Write(logger, LogLevel.Information, 2105, nameof(AgentTurnCancelled), null);

    public static void AgentToolInvoked(this ILogger logger, string tool)
        => Write(logger, LogLevel.Debug, 2106, nameof(AgentToolInvoked), null, tool);

    public static void AgentConsentGranted(this ILogger logger)
        => Write(logger, LogLevel.Information, 2107, nameof(AgentConsentGranted), null);

    public static void AgentMutationsGranted(this ILogger logger, string tools)
        => Write(logger, LogLevel.Information, 2108, nameof(AgentMutationsGranted), null, tools);

    public static void AgentBackendChanged(this ILogger logger, string backend)
        => Write(logger, LogLevel.Information, 2111, nameof(AgentBackendChanged), null, backend);

    public static void AgentCliDetectionFailed(this ILogger logger, Exception exception, string backend)
        => Write(logger, LogLevel.Warning, 2112, nameof(AgentCliDetectionFailed), exception, backend);

    public static void AgentModelsLoaded(this ILogger logger, string backend, int count)
        => Write(logger, LogLevel.Information, 2114, nameof(AgentModelsLoaded), null, backend, count);

    public static void AgentModelsFailed(this ILogger logger, Exception exception, string backend)
        => Write(logger, LogLevel.Warning, 2115, nameof(AgentModelsFailed), exception, backend);

    public static void AgentQuestionPrefilled(this ILogger logger, string question)
        => Write(logger, LogLevel.Debug, 2116, nameof(AgentQuestionPrefilled), null, question);

    public static void ChatHistoryLoaded(this ILogger logger, int count)
        => Write(logger, LogLevel.Debug, 2117, nameof(ChatHistoryLoaded), null, count);

    public static void ChatHistoryReadFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 2118, nameof(ChatHistoryReadFailed), exception, path);

    public static void ChatHistoryWriteFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 2119, nameof(ChatHistoryWriteFailed), exception, path);

    public static void ChatRestoredSessionDropped(this ILogger logger)
        => Write(logger, LogLevel.Information, 2120, nameof(ChatRestoredSessionDropped), null);

    public static void ChatHistoryCleared(this ILogger logger, int count)
        => Write(logger, LogLevel.Information, 2121, nameof(ChatHistoryCleared), null, count);

    public static void AgentTranscriptStarted(this ILogger logger, string path)
        => Write(logger, LogLevel.Debug, 2122, nameof(AgentTranscriptStarted), null, path);

    public static void AgentTranscriptFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 2123, nameof(AgentTranscriptFailed), exception, path);

    public static void ChatRewound(this ILogger logger, int count)
        => Write(logger, LogLevel.Information, 2125, nameof(ChatRewound), null, count);

    public static void AgentNavigationDeferred(this ILogger logger, string page)
        => Write(logger, LogLevel.Debug, 2126, nameof(AgentNavigationDeferred), null, page);

    public static void ViewCaptured(this ILogger logger, string path, int width, int height)
        => Write(logger, LogLevel.Information, 2200, nameof(ViewCaptured), null, path, width, height);

    public static void ViewCaptureFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 2201, nameof(ViewCaptureFailed), exception, path);

    public static void GalleryStarted(this ILogger logger, int cases, int themes, string directory)
        => Write(logger, LogLevel.Information, 2202, nameof(GalleryStarted), null, cases, themes, directory);

    public static void GalleryFinished(this ILogger logger, int frames, int skipped, long elapsedMs)
        => Write(logger, LogLevel.Information, 2203, nameof(GalleryFinished), null, frames, skipped, elapsedMs);

    public static void GalleryCaseFailed(this ILogger logger, Exception exception, string @case)
        => Write(logger, LogLevel.Warning, 2204, nameof(GalleryCaseFailed), exception, @case);

    public static void GalleryStateSkipped(this ILogger logger, string state, int cases)
        => Write(logger, LogLevel.Information, 2205, nameof(GalleryStateSkipped), null, state, cases);

    public static void MachineProfileCaptured(this ILogger logger, string profile)
        => Write(logger, LogLevel.Information, 2302, nameof(MachineProfileCaptured), null, profile);

    public static void DiagnosticsSessionStarted(this ILogger logger, string sessionId, int processId, string buildVersion)
        => Write(logger, LogLevel.Information, 2303, nameof(DiagnosticsSessionStarted), null, sessionId, processId, buildVersion);

    public static void DiagnosticsBundleSaveFailed(this ILogger logger, Exception exception, string directory)
        => Write(logger, LogLevel.Error, 2304, nameof(DiagnosticsBundleSaveFailed), exception, directory);

    public static void LogsReportOpenFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2305, nameof(LogsReportOpenFailed), exception);

    public static void CleanupRunStarted(this ILogger logger, int targets, long plannedBytes)
        => Write(logger, LogLevel.Information, 2400, nameof(CleanupRunStarted), null, targets, plannedBytes);

    public static void CleanupRunFinished(this ILogger logger, int deleted, long freedBytes, int skipped)
        => Write(logger, LogLevel.Information, 2401, nameof(CleanupRunFinished), null, deleted, freedBytes, skipped);

    public static void CleanupRunFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2402, nameof(CleanupRunFailed), exception);

    public static void CleanupRunCancelled(this ILogger logger, int deleted, long freedBytes)
        => Write(logger, LogLevel.Information, 2403, nameof(CleanupRunCancelled), null, deleted, freedBytes);

    public static void CleanupMeasureFailed(this ILogger logger, Exception exception, string targetId)
        => Write(logger, LogLevel.Warning, 2404, nameof(CleanupMeasureFailed), exception, targetId);

    public static void CleanupRunRequested(this ILogger logger, int targets, long plannedBytes)
        => Write(logger, LogLevel.Information, 2405, nameof(CleanupRunRequested), null, targets, plannedBytes);

    public static void CleanupRunDeclined(this ILogger logger, string consent)
        => Write(logger, LogLevel.Warning, 2406, nameof(CleanupRunDeclined), null, consent);

    public static void DeveloperCleanupFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2407, nameof(DeveloperCleanupFailed), exception);

    public static void DeveloperCleanupFinished(this ILogger logger, int deleted, long bytes, int skipped, bool cancelled)
        => Write(logger, LogLevel.Information, 2408, nameof(DeveloperCleanupFinished), null, deleted, bytes, skipped, cancelled);

    public static void ProjectCleanupFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2409, nameof(ProjectCleanupFailed), exception);

    public static void ProjectCleanupFinished(this ILogger logger, int deleted, long bytes, int skipped, bool cancelled)
        => Write(logger, LogLevel.Information, 2410, nameof(ProjectCleanupFinished), null, deleted, bytes, skipped, cancelled);

    public static void WorkloadCleanupFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2411, nameof(WorkloadCleanupFailed), exception);

    public static void WorkloadCleanupFinished(this ILogger logger, string outcome, int? exitCode, string logPath)
        => Write(logger, LogLevel.Information, 2412, nameof(WorkloadCleanupFinished), null, outcome, exitCode, logPath);

    public static void DotNetCleanFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2413, nameof(DotNetCleanFailed), exception);

    public static void DotNetCleanFinished(this ILogger logger, string outcome, int? exitCode, string logPath)
        => Write(logger, LogLevel.Information, 2414, nameof(DotNetCleanFinished), null, outcome, exitCode, logPath);

    public static void SplashTransactionCompleted(this ILogger logger, string name, double elapsed)
        => Write(logger, LogLevel.Information, 2306, nameof(SplashTransactionCompleted), null, name, elapsed);

    public static void SplashSpanSlow(this ILogger logger, string name, double elapsed)
        => Write(logger, LogLevel.Warning, 2307, nameof(SplashSpanSlow), null, name, elapsed);

    public static void SplashSpanCompleted(this ILogger logger, string name, double elapsed)
        => Write(logger, LogLevel.Debug, 2308, nameof(SplashSpanCompleted), null, name, elapsed);

    public static void AppSessionStarting(this ILogger logger, string marker)
        => Write(logger, LogLevel.Information, 2500, nameof(AppSessionStarting), null, marker);

    public static void AppRestartingAsAdmin(this ILogger logger)
        => Write(logger, LogLevel.Information, 2501, nameof(AppRestartingAsAdmin), null);

    public static void AppStartupFatal(this ILogger logger, Exception exception, string appName)
        => Write(logger, LogLevel.Critical, 2502, nameof(AppStartupFatal), exception, appName);

    public static void AppNetworkDrivesRestoreFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2503, nameof(AppNetworkDrivesRestoreFailed), exception);

    public static void AppStartedElevated(this ILogger logger)
        => Write(logger, LogLevel.Information, 2504, nameof(AppStartedElevated), null);

    public static void AppStartedStandard(this ILogger logger)
        => Write(logger, LogLevel.Information, 2505, nameof(AppStartedStandard), null);

    public static void AppElevationRejected(this ILogger logger)
        => Write(logger, LogLevel.Information, 2506, nameof(AppElevationRejected), null);

    public static void AppFirstLaunchWelcomeShown(this ILogger logger)
        => Write(logger, LogLevel.Information, 2507, nameof(AppFirstLaunchWelcomeShown), null);

    public static void AppElevationPromptDisabled(this ILogger logger)
        => Write(logger, LogLevel.Information, 2508, nameof(AppElevationPromptDisabled), null);

    public static void AppElevationPromptFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2509, nameof(AppElevationPromptFailed), exception);

    public static void GalleryRenderFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Critical, 2510, nameof(GalleryRenderFailed), exception);

    public static void HeadlessSyncStartupFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Critical, 2511, nameof(HeadlessSyncStartupFailed), exception);

    public static void UnhandledDomainException(this ILogger logger, Exception? exception)
        => Write(logger, LogLevel.Critical, 2512, nameof(UnhandledDomainException), exception);

    public static void UnhandledUiException(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2513, nameof(UnhandledUiException), exception);

    public static void ThemePackSkipped(this ILogger logger, Exception exception, string themePackPath)
        => Write(logger, LogLevel.Warning, 2514, nameof(ThemePackSkipped), exception, themePackPath);

    public static void UpdateAutoDisabled(this ILogger logger)
        => Write(logger, LogLevel.Information, 2515, nameof(UpdateAutoDisabled), null);

    public static void UpdateBgTokenDisposed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 2516, nameof(UpdateBgTokenDisposed), exception);

    public static void UpdateBgLoopStopped(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 2517, nameof(UpdateBgLoopStopped), exception);

    public static void UpdateCheckSkippedWelcome(this ILogger logger)
        => Write(logger, LogLevel.Debug, 2518, nameof(UpdateCheckSkippedWelcome), null);

    public static void UpdateCheckSkippedDisabled(this ILogger logger)
        => Write(logger, LogLevel.Debug, 2519, nameof(UpdateCheckSkippedDisabled), null);

    public static void UpdateCheckSkippedKind(this ILogger logger, KeepShell.Updates.UpdateKind kind)
        => Write(logger, LogLevel.Debug, 2520, nameof(UpdateCheckSkippedKind), null, kind);

    public static void UpdateBgCancelled(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 2521, nameof(UpdateBgCancelled), exception);

    public static void UpdateBgFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Error, 2522, nameof(UpdateBgFailed), exception);

    public static void UpdateInstallTokenDisposed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 2523, nameof(UpdateInstallTokenDisposed), exception);

    public static void UpdateInstallTokenDisposedBeforeCancel(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 2524, nameof(UpdateInstallTokenDisposedBeforeCancel), exception);

    public static void UpdateInstallTokenDisposedOnDispose(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Debug, 2525, nameof(UpdateInstallTokenDisposedOnDispose), exception);

    public static bool TryGetTemplate(int eventId, [NotNullWhen(true)] out string? template)
    {
        if (!EventIds.Contains(eventId))
        {
            template = null;
            return false;
        }

        template = SpaceSnoop.Wpf.Localization.LogLocalization.Get(eventId);
        return true;
    }

    private static void Write(
        ILogger logger,
        LogLevel level,
        int eventId,
        string eventName,
        Exception? exception,
        params object?[] args)
    {
        if (!logger.IsEnabled(level))
        {
            return;
        }

        var template = SpaceSnoop.Wpf.Localization.LogLocalization.Get(eventId);
#pragma warning disable CA2254 // Localized message templates are keyed by static EventId.
        logger.Log(level, new EventId(eventId, eventName), exception, template, args);
#pragma warning restore CA2254
    }
}
