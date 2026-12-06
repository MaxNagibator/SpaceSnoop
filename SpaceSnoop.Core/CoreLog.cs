using Microsoft.Extensions.Logging;
using SpaceSnoop.Core.Cleanup;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;

namespace SpaceSnoop.Core;

internal static partial class CoreLog
{
    private static readonly FrozenSet<int> EventIds = FrozenSet.Create(
        1510, 1511, 1512, 1524, 1525, 1513, 1518, 1514, 1515, 1516, 1517, 1519, 1530, 1531, 1532, 1533, 1534, 1535, 1536, 1550, 1551, 1540, 1541, 1542, 1543, 1544, 1545, 1546, 1547, 1548, 1549, 1560, 1561, 1562, 1570, 1571);

    public static void SyncFileApplied(this ILogger logger, SyncAction action, string relativePath)
        => Write(logger, LogLevel.Debug, 1510, nameof(SyncFileApplied), null, action, relativePath);

    public static void SyncFileFailed(this ILogger logger, Exception exception, SyncAction action, string relativePath)
        => Write(logger, LogLevel.Warning, 1511, nameof(SyncFileFailed), exception, action, relativePath);

    public static void CompareDirectorySkipped(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1512, nameof(CompareDirectorySkipped), exception, path);

    public static void CompareDirectorySkippedAgain(this ILogger logger, string path, string errorType, string reason)
        => Write(logger, LogLevel.Warning, 1524, nameof(CompareDirectorySkippedAgain), null, path, errorType, reason);

    public static void CompareDirectoriesSkippedTotal(this ILogger logger, int count)
        => Write(logger, LogLevel.Warning, 1525, nameof(CompareDirectoriesSkippedTotal), null, count);

    public static void ScanDirectorySkipped(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1513, nameof(ScanDirectorySkipped), exception, path);

    public static void ScanDirectorySkippedAgain(this ILogger logger, string path, string errorType, string reason)
        => Write(logger, LogLevel.Warning, 1518, nameof(ScanDirectorySkippedAgain), null, path, errorType, reason);

    public static void ScanReparsePointSkipped(this ILogger logger, string path)
        => Write(logger, LogLevel.Debug, 1514, nameof(ScanReparsePointSkipped), null, path);

    public static void CompareReparsePointSkipped(this ILogger logger, string path)
        => Write(logger, LogLevel.Debug, 1515, nameof(CompareReparsePointSkipped), null, path);

    public static void SyncDeleteBlocked(this ILogger logger, SyncAction action, string relativePath)
        => Write(logger, LogLevel.Warning, 1516, nameof(SyncDeleteBlocked), null, action, relativePath);

    public static void SyncTypeConflictBlocked(this ILogger logger, SyncAction action, string relativePath, FileTypeConflict conflict)
        => Write(logger, LogLevel.Warning, 1517, nameof(SyncTypeConflictBlocked), null, action, relativePath, conflict);

    public static void SyncPermanentNetworkDelete(this ILogger logger, string kind, string path)
        => Write(logger, LogLevel.Information, 1519, nameof(SyncPermanentNetworkDelete), null, kind, path);

    public static void ProjectCleanupTargetStarted(this ILogger logger, string path)
        => Write(logger, LogLevel.Information, 1530, nameof(ProjectCleanupTargetStarted), null, path);

    public static void ProjectCleanupTargetFinished(this ILogger logger, string path, int deleted, long bytes)
        => Write(logger, LogLevel.Information, 1531, nameof(ProjectCleanupTargetFinished), null, path, deleted, bytes);

    public static void ProjectCleanupRootsRejected(this ILogger logger, Exception exception, string roots)
        => Write(logger, LogLevel.Warning, 1532, nameof(ProjectCleanupRootsRejected), exception, roots);

    public static void ProjectCleanupTargetFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1533, nameof(ProjectCleanupTargetFailed), exception, path);

    public static void ProjectCleanupFileSkipped(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1534, nameof(ProjectCleanupFileSkipped), exception, path);

    public static void ProjectCleanupRestoreFailed(this ILogger logger, Exception exception, string path, string staged)
        => Write(logger, LogLevel.Warning, 1535, nameof(ProjectCleanupRestoreFailed), exception, path, staged);

    public static void ProjectCleanupStagingKept(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1536, nameof(ProjectCleanupStagingKept), exception, path);

    public static void DuplicatesFinished(this ILogger logger, int groups, long reclaimableBytes, int examined)
        => Write(logger, LogLevel.Information, 1550, nameof(DuplicatesFinished), null, groups, reclaimableBytes, examined);

    public static void DuplicateFileSkipped(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1551, nameof(DuplicateFileSkipped), exception, path);

    public static void CleanupStarted(this ILogger logger, string targetId)
        => Write(logger, LogLevel.Information, 1540, nameof(CleanupStarted), null, targetId);

    public static void CleanupFinished(this ILogger logger, string targetId, int deleted, long freedBytes)
        => Write(logger, LogLevel.Information, 1541, nameof(CleanupFinished), null, targetId, deleted, freedBytes);

    public static void CleanupFileFailed(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1542, nameof(CleanupFileFailed), exception, path);

    public static void CleanupDirectorySkipped(this ILogger logger, Exception exception, string path)
        => Write(logger, LogLevel.Warning, 1543, nameof(CleanupDirectorySkipped), exception, path);

    public static void CleanupTargetUnavailable(this ILogger logger, string targetId, CleanupAvailability availability)
        => Write(logger, LogLevel.Warning, 1544, nameof(CleanupTargetUnavailable), null, targetId, availability);

    public static void NuGetCleanupStarted(this ILogger logger, int caches)
        => Write(logger, LogLevel.Information, 1545, nameof(NuGetCleanupStarted), null, caches);

    public static void NuGetCleanupCompleted(this ILogger logger, int deletedFiles, long freedBytes, int skipped, int errors, bool cancelled)
        => Write(logger, LogLevel.Information, 1546, nameof(NuGetCleanupCompleted), null, deletedFiles, freedBytes, skipped, errors, cancelled);

    public static void NuGetCleanupFailed(this ILogger logger, Exception exception)
        => Write(logger, LogLevel.Warning, 1547, nameof(NuGetCleanupFailed), exception);

    public static void NuGetCacheScanFailed(this ILogger logger, Exception exception, string kind, string path, bool packageExcluded)
        => Write(logger, LogLevel.Warning, 1548, nameof(NuGetCacheScanFailed), exception, kind, path, packageExcluded);

    public static void NuGetCacheScanCompleted(this ILogger logger, string kind, string path, int files, long bytes, int errors, int excludedPackages)
        => Write(logger, LogLevel.Information, 1549, nameof(NuGetCacheScanCompleted), null, kind, path, files, bytes, errors, excludedPackages);

    public static void MftScanCompleted(this ILogger logger, string path, int records, long extraNames, long extraNameBytes, string report)
        => Write(logger, LogLevel.Information, 1560, nameof(MftScanCompleted), null, path, records, extraNames, extraNameBytes, report);

    public static void MftUsnRefreshed(this ILogger logger, char letter, int uniqueRecords, int events, int openDirty, double elapsedMs)
        => Write(logger, LogLevel.Information, 1561, nameof(MftUsnRefreshed), null, letter, uniqueRecords, events, openDirty, elapsedMs);

    public static void MftUsnFallback(this ILogger logger, char letter, string reason, int win32Error)
        => Write(logger, LogLevel.Warning, 1562, nameof(MftUsnFallback), null, letter, reason, win32Error);

    public static void NetworkDriveRestored(this ILogger logger, string localName, string remotePath)
        => Write(logger, LogLevel.Information, 1570, nameof(NetworkDriveRestored), null, localName, remotePath);

    public static void NetworkDriveRestoreFailed(this ILogger logger, string localName, string remotePath, int errorCode, string reason)
        => Write(logger, LogLevel.Warning, 1571, nameof(NetworkDriveRestoreFailed), null, localName, remotePath, errorCode, reason);


    public static bool TryGetTemplate(int eventId, [NotNullWhen(true)] out string? template)
    {
        if (!EventIds.Contains(eventId))
        {
            template = null;
            return false;
        }

        template = CoreLoc.Get($"Log.{eventId}");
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

        var template = CoreLoc.Get($"Log.{eventId}");
#pragma warning disable CA2254 // Localized message templates are keyed by static EventId.
        logger.Log(level, new EventId(eventId, eventName), exception, template, args);
#pragma warning restore CA2254
    }
}
