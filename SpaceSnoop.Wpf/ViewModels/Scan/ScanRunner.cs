using System.IO;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class ScanRunner(
    DiskSpaceCalculator calculator,
    MftScanner mftScanner,
    ScanPreferences preferences,
    ILogger<ScanRunner> logger)
{
    public ScanOutcome Run(
        DirectoryInfo directory,
        int parallelism,
        ScanProgress progress,
        CancellationToken cancel,
        MftUsnLostMarksMode lostMarksMode = MftUsnLostMarksMode.Consume)
    {
        if (preferences.MftEnabled && !DiskSpaceCalculator.IsReparsePoint(directory) && TryReadMft(directory, progress, cancel, lostMarksMode) is { } outcome)
        {
            return outcome;
        }

        progress.NotifyVolumeReady();

        var root = parallelism > 1
            ? calculator.CalculateMultithreaded(directory, parallelism, progress, cancel)
            : calculator.Calculate(directory, progress, cancel);

        return new(root, ScanNotes.ForTraversal(parallelism));
    }

    internal static bool IsVolumeRoot(DirectoryInfo directory)
    {
        return directory.Parent is null;
    }

    internal static int AcknowledgeUsnResult(ScanNotes notes)
    {
        return notes.UsnLostMarksReceipt.HasTarget
            ? notes.UsnLostMarksReceipt.Acknowledge()
            : notes.UsnLostMarks;
    }

    internal bool HasUsnCacheFor(string path)
    {
        return mftScanner.HasUsnCacheFor(path);
    }

    internal void InvalidateUsnCache(string? path = null)
    {
        mftScanner.InvalidateUsnCache(path);
    }

    internal ScanOutcome? TryReadMft(
        DirectoryInfo directory,
        ScanProgress progress,
        CancellationToken cancel,
        MftUsnLostMarksMode lostMarksMode = MftUsnLostMarksMode.Consume)
    {
        if (preferences.MftRootOnly && !IsVolumeRoot(directory))
        {
            logger.MftSkippedForSubdirectory(directory.FullName);
            return null;
        }

        var mode = preferences.MftRawDisk ? MftReadMode.RawDisk : MftReadMode.Volume;

        try
        {
            var scan = mftScanner.TryCalculate(directory, progress, out var availability, mode, cancel, lostMarksMode);

            if (scan is null)
            {
                logger.MftUnavailable(directory.FullName, availability);
                return null;
            }

            if (scan.FallbackReason is not null)
            {
                AppLog.MftRawDiskFallback(logger, directory.FullName, scan.FallbackReason);
            }

            if (!scan.IsComplete)
            {
                logger.MftScanIncomplete(
                    directory.FullName,
                    scan.DroppedObjects,
                    scan.DroppedBytes,
                    scan.PartialRecords,
                    scan.UnknownSizeFiles,
                    scan.Report);
            }

            return new(
                scan.Root,
                new(
                    true,
                    scan.Threads,
                    scan.ExtraNameBytes,
                    scan.DroppedObjects,
                    scan.DroppedBytes,
                    scan.UnknownSizeFiles,
                    scan.PartialRecords,
                    scan.UsedUsn,
                    scan.UsnLostMarks,
                    scan.UsnLostMarksReceipt));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.MftFailed(exception.Unwrap(), directory.FullName);
            progress.Reset();
            return null;
        }
    }
}

public readonly record struct ScanOutcome(DirectorySpace Root, ScanNotes Notes);

public readonly record struct ScanNotes(
    bool UsedMft,
    int Parallelism,
    long ExtraNameBytes,
    long DroppedObjects,
    long DroppedBytes,
    long UnknownSizeFiles,
    long PartialRecords,
    bool UsedUsn = false,
    int UsnLostMarks = 0,
    MftUsnLostMarksReceipt UsnLostMarksReceipt = default)
{
    public bool HasDrops => DroppedObjects > 0 || UnknownSizeFiles > 0 || PartialRecords > 0;

    public string Engine => UsedMft ? "mft" : "directories";

    public static ScanNotes ForTraversal(int parallelism)
    {
        return new(false, Math.Max(1, parallelism), 0, 0, 0, 0, 0);
    }
}
