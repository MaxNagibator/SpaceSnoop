using Microsoft.Extensions.Logging;
using SpaceSnoop.Core.Cleanup;

namespace SpaceSnoop.Core;

internal static partial class CoreLog
{
    [LoggerMessage(EventId = 1510, Level = LogLevel.Debug, Message = "Sync: {Action} \"{RelativePath}\"")]
    public static partial void SyncFileApplied(this ILogger logger, SyncAction action, string relativePath);

    [LoggerMessage(EventId = 1511, Level = LogLevel.Warning, Message = "Sync: failed to {Action} \"{RelativePath}\"")]
    public static partial void SyncFileFailed(this ILogger logger, Exception exception, SyncAction action, string relativePath);

    [LoggerMessage(EventId = 1512, Level = LogLevel.Warning, Message = "Compare: directory skipped (access denied) \"{Path}\"")]
    public static partial void CompareDirectorySkipped(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1524, Level = LogLevel.Warning, Message = "Compare: directory skipped \"{Path}\" ({ErrorType}: {Reason}); stack trace logged on first skip")]
    public static partial void CompareDirectorySkippedAgain(this ILogger logger, string path, string errorType, string reason);

    [LoggerMessage(EventId = 1525, Level = LogLevel.Warning, Message = "Compare: skipped {Count} directories")]
    public static partial void CompareDirectoriesSkippedTotal(this ILogger logger, int count);

    [LoggerMessage(EventId = 1513, Level = LogLevel.Warning, Message = "Scan: directory skipped \"{Path}\"")]
    public static partial void ScanDirectorySkipped(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1518, Level = LogLevel.Warning, Message = "Scan: directory skipped \"{Path}\" ({ErrorType}: {Reason}); stack trace logged on first skip")]
    public static partial void ScanDirectorySkippedAgain(this ILogger logger, string path, string errorType, string reason);

    [LoggerMessage(EventId = 1514, Level = LogLevel.Debug, Message = "Scan: skipped reparse point \"{Path}\"")]
    public static partial void ScanReparsePointSkipped(this ILogger logger, string path);

    [LoggerMessage(EventId = 1515, Level = LogLevel.Debug, Message = "Compare: skipped reparse point \"{Path}\"")]
    public static partial void CompareReparsePointSkipped(this ILogger logger, string path);

    [LoggerMessage(EventId = 1516, Level = LogLevel.Warning, Message = "Sync: {Action} \"{RelativePath}\" rejected because traversal on that side is incomplete")]
    public static partial void SyncDeleteBlocked(this ILogger logger, SyncAction action, string relativePath);

    [LoggerMessage(
        EventId = 1517,
        Level = LogLevel.Warning,
        Message = "Sync: {Action} \"{RelativePath}\" rejected due to entry type conflict ({Conflict})")]
    public static partial void SyncTypeConflictBlocked(this ILogger logger, SyncAction action, string relativePath, FileTypeConflict conflict);

    [LoggerMessage(EventId = 1519, Level = LogLevel.Information, Message = "Sync: permanent network delete ({Kind}) \"{Path}\"")]
    public static partial void SyncPermanentNetworkDelete(this ILogger logger, string kind, string path);

    [LoggerMessage(EventId = 1530, Level = LogLevel.Information, Message = "Project cleanup: started target \"{Path}\"")]
    public static partial void ProjectCleanupTargetStarted(this ILogger logger, string path);

    [LoggerMessage(EventId = 1531, Level = LogLevel.Information, Message = "Project cleanup: \"{Path}\" – recycled {Deleted} files, {Bytes} B")]
    public static partial void ProjectCleanupTargetFinished(this ILogger logger, string path, int deleted, long bytes);

    [LoggerMessage(EventId = 1532, Level = LogLevel.Warning, Message = "Project cleanup: roots validation failed \"{Roots}\"")]
    public static partial void ProjectCleanupRootsRejected(this ILogger logger, Exception exception, string roots);

    [LoggerMessage(EventId = 1533, Level = LogLevel.Warning, Message = "Project cleanup: directory not cleaned \"{Path}\"")]
    public static partial void ProjectCleanupTargetFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1534, Level = LogLevel.Warning, Message = "Project cleanup: file left in place \"{Path}\"")]
    public static partial void ProjectCleanupFileSkipped(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1535, Level = LogLevel.Warning, Message = "Project cleanup: failed to restore \"{Path}\" from \"{Staged}\"")]
    public static partial void ProjectCleanupRestoreFailed(this ILogger logger, Exception exception, string path, string staged);

    [LoggerMessage(EventId = 1536, Level = LogLevel.Warning, Message = "Project cleanup: staging directory kept \"{Path}\"")]
    public static partial void ProjectCleanupStagingKept(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1550, Level = LogLevel.Information, Message = "Duplicates: {Groups} groups, reclaimable {ReclaimableBytes} B, checked {Examined} files")]
    public static partial void DuplicatesFinished(this ILogger logger, int groups, long reclaimableBytes, int examined);

    [LoggerMessage(EventId = 1551, Level = LogLevel.Warning, Message = "Duplicates: file skipped \"{Path}\"")]
    public static partial void DuplicateFileSkipped(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1540, Level = LogLevel.Information, Message = "Cleanup: started target \"{TargetId}\"")]
    public static partial void CleanupStarted(this ILogger logger, string targetId);

    [LoggerMessage(EventId = 1541, Level = LogLevel.Information, Message = "Cleanup: target \"{TargetId}\" – deleted {Deleted}, freed {FreedBytes} B")]
    public static partial void CleanupFinished(this ILogger logger, string targetId, int deleted, long freedBytes);

    [LoggerMessage(EventId = 1542, Level = LogLevel.Warning, Message = "Cleanup: failed to delete \"{Path}\"")]
    public static partial void CleanupFileFailed(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1543, Level = LogLevel.Warning, Message = "Cleanup: directory skipped \"{Path}\"")]
    public static partial void CleanupDirectorySkipped(this ILogger logger, Exception exception, string path);

    [LoggerMessage(EventId = 1544, Level = LogLevel.Warning, Message = "Cleanup: target \"{TargetId}\" unavailable ({Availability})")]
    public static partial void CleanupTargetUnavailable(this ILogger logger, string targetId, CleanupAvailability availability);

    [LoggerMessage(EventId = 1545, Level = LogLevel.Information, Message = "NuGet cleanup: started {Caches} categories")]
    public static partial void NuGetCleanupStarted(this ILogger logger, int caches);

    [LoggerMessage(EventId = 1546, Level = LogLevel.Information, Message = "NuGet cleanup: deleted {DeletedFiles}, {FreedBytes} B, skipped {Skipped}, errors {Errors}, cancelled {Cancelled}")]
    public static partial void NuGetCleanupCompleted(this ILogger logger, int deletedFiles, long freedBytes, int skipped, int errors, bool cancelled);

    [LoggerMessage(EventId = 1547, Level = LogLevel.Warning, Message = "NuGet cleanup failed")]
    public static partial void NuGetCleanupFailed(this ILogger logger, Exception exception);

    [LoggerMessage(EventId = 1548, Level = LogLevel.Warning, Message = "NuGet scan {Kind}: \"{Path}\", package excluded: {PackageExcluded}")]
    public static partial void NuGetCacheScanFailed(this ILogger logger, Exception exception, string kind, string path, bool packageExcluded);

    [LoggerMessage(EventId = 1549, Level = LogLevel.Information, Message = "NuGet scan {Kind}: \"{Path}\", files {Files}, bytes {Bytes}, errors {Errors}, excluded packages {ExcludedPackages}")]
    public static partial void NuGetCacheScanCompleted(this ILogger logger, string kind, string path, int files, long bytes, int errors, int excludedPackages);

    [LoggerMessage(
        EventId = 1560,
        Level = LogLevel.Information,
        Message = "$MFT scan: \"{Path}\", records {Records}, duplicate hardlink names {ExtraNames} ({ExtraNameBytes} B) ({Report})")]
    public static partial void MftScanCompleted(
        this ILogger logger,
        string path,
        int records,
        long extraNames,
        long extraNameBytes,
        string report);

    [LoggerMessage(
        EventId = 1561,
        Level = LogLevel.Information,
        Message = "Volume {Letter} USN index: updated {UniqueRecords} records (events {Events}, open dirty {OpenDirty}), {ElapsedMs:F1} ms")]
    public static partial void MftUsnRefreshed(
        this ILogger logger,
        char letter,
        int uniqueRecords,
        int events,
        int openDirty,
        double elapsedMs);

    [LoggerMessage(
        EventId = 1562,
        Level = LogLevel.Warning,
        Message = "Volume {Letter} USN index: falling back to full $MFT read ({Reason}, Win32 error {Win32Error})")]
    public static partial void MftUsnFallback(
        this ILogger logger,
        char letter,
        string reason,
        int win32Error);

    [LoggerMessage(EventId = 1570, Level = LogLevel.Information, Message = "Network drive {LocalName} restored in elevated session: \"{RemotePath}\"")]
    public static partial void NetworkDriveRestored(this ILogger logger, string localName, string remotePath);

    [LoggerMessage(EventId = 1571, Level = LogLevel.Warning, Message = "Network drive {LocalName} \"{RemotePath}\" not restored: Win32 error {ErrorCode} ({Reason})")]
    public static partial void NetworkDriveRestoreFailed(this ILogger logger, string localName, string remotePath, int errorCode, string reason);
}
