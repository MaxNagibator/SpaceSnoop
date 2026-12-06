using SpaceSnoop.Core.Export;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanViewModel : IScanAutomation
{
    internal TimeSpan LastScanElapsed { get; private set; }

    internal int LastScanParallelism { get; private set; } = 1;

    internal ScanNotes LastScanNotes { get; private set; }
    bool IScanAutomation.IsScanning => IsBusy;

    string IScanAutomation.ResultPath => Summary.ResultPath;

    string IScanAutomation.ResultSizeText => CurrentRoot is { } root ? SizeFormatter.FormatEnglish(root.TotalSize) : Summary.ResultSizeText;

    string IScanAutomation.ResultFileCountText => Summary.ResultFileCountText;

    string IScanAutomation.ResultDirCountText => Summary.ResultDirCountText;

    string IScanAutomation.ResultRateText => CurrentRoot is { } root
        ? PerformanceText.Rate(new(string.Empty, root.TotalFileCount, root.TotalSize, LastScanElapsed, LogicalBytes: true), english: true) ?? "–"
        : Summary.ResultRateText;

    TimeSpan IScanAutomation.LastScanElapsed => LastScanElapsed;

    internal Func<ScanExportModel>? CaptureExportBuilder(int depth, int entryLimit)
    {
        if (CurrentRoot is not { } root)
        {
            return null;
        }

        var notes = LastScanNotes;
        var engine = notes.Parallelism > 0 ? notes.Engine : "directories";
        var options = new ScanExportOptions(depth, LastScanParallelism > 1, LastScanParallelism, engine);
        var exportNotes = ScanExportNotes.From(
            notes.ExtraNameBytes,
            notes.DroppedObjects,
            notes.DroppedBytes,
            notes.UnknownSizeFiles,
            notes.PartialRecords);

        var path = root.AbsolutePath;

        return () => ScanExport.Build(root, path, options, AppInfo.Version, entryLimit) with
        {
            Notes = exportNotes,
        };
    }

    internal void SelectPathForAutomation(string path, bool remember = true)
    {
        if (remember)
        {
            var known = Drives.HasDrive(path);
            Drives.AddDrive(path);

            if (!known)
            {
                Drives.LoadDriveLabels();
            }
        }

        SelectedDrive = path;
    }

    internal Task ScanFromAutomationAsync(string path, CancellationToken cancellationToken)
    {
        SelectPathForAutomation(path, remember: false);

        return ScanAsync(path, cancellationToken);
    }

    private int _driveLabelsVersion;

    internal Task PendingDriveLabelsReload { get; private set; } = Task.CompletedTask;

    internal void ApplyScanResult(DirectorySpace result, TimeSpan elapsed, PerformanceTraversal? traversal, ScanNotes notes)
    {
        if (ApplyScanResultCore(result, elapsed, traversal, notes, DriveCapacity.TryRead(result.AbsolutePath)))
        {
            ScheduleDriveLabelsReload();
        }
    }

    internal void ApplyScanResult(
        DirectorySpace result,
        TimeSpan elapsed,
        PerformanceTraversal? traversal,
        ScanNotes notes,
        DriveCapacity? driveCapacity)
    {
        if (ApplyScanResultCore(result, elapsed, traversal, notes, driveCapacity))
        {
            ScheduleDriveLabelsReload();
        }
    }

    private void ScheduleDriveLabelsReload()
    {
        var selected = SelectedDrive;
        var version = Interlocked.Increment(ref _driveLabelsVersion);
        PendingDriveLabelsReload = Drives.ReloadLabelsAsync(
            selected,
            _uiDispatcher,
            () => Volatile.Read(ref _driveLabelsVersion) == version);
    }

    private bool ApplyScanResultCore(
        DirectorySpace result,
        TimeSpan elapsed,
        PerformanceTraversal? traversal,
        ScanNotes notes,
        DriveCapacity? driveCapacity)
    {
        var incomingSeq = result.Store?.SnapshotSequence ?? 0;

        if (incomingSeq > 0 && ScanTreeEditor.HasNewerRootInStore(Roots, result.AbsolutePath, incomingSeq))
        {
            return false;
        }

        Interlocked.Increment(ref _scanVersion);
        CancelPendingMemoryReturn();
        var usnLostMarks = notes.UsedUsn ? ScanRunner.AcknowledgeUsnResult(notes) : notes.UsnLostMarks;
        var previous = ScanTreeEditor.RemoveRoot(Roots, result.AbsolutePath);

        for (var i = 0; i < previous.Count; i++)
        {
            if (previous[i].Space is DirectorySpace prevDir
                && !ReferenceEquals(prevDir.Store, result.Store)
                && previous[i].UsnLedgerSlot is { } prevSlot)
            {
                usnLostMarks += prevSlot.Ledger.ConsumeUnacknowledged(prevSlot.DirIndex, prevSlot.SlotGeneration);
            }
        }

        var preserveExistingFreshMarks = ScanTreeEditor.HasRemainingAncestorOrSameOwnerInStore(Roots, result);
        var excludedDescendants = preserveExistingFreshMarks
            ? null
            : ScanTreeEditor.CollectRemainingDescendantDirIndicesInStore(Roots, result);
        var (transferred, lost) = ScanTreeEditor.TransferMarks(
            previous,
            result,
            Marks.HasMarked,
            usnLostMarks,
            notes.UsnLostMarksReceipt,
            preserveExistingFreshMarks,
            excludedDescendants);

        foreach (var prevRoot in previous)
        {
            if (prevRoot.Space is DirectorySpace prevDir
                && !ReferenceEquals(prevDir, result)
                && prevDir.Store is not null
                && !ReferenceEquals(prevDir.Store, result.Store))
            {
                ScanTreeEditor.RestoreUnownedMarksInStore(Roots, prevDir);
            }
        }

        var node = _nodeFactory.CreateRoot(result, Sort.State, driveCapacity);
        node.IsExpanded = true;

        if (result.Store?.UsnLostMarksLedger is { } ledger && result.DirIndex >= 0)
        {
            var slotGeneration = ledger.GetSlotGeneration(result.DirIndex);

            if (slotGeneration > 0)
            {
                node.UsnLedgerSlot = (ledger, result.DirIndex, slotGeneration);
            }
        }

        Roots.Insert(0, node);

        if (ViewMode == ScanViewMode.Treemap)
        {
            Treemap.SetRoot(node);
        }
        else
        {
            Treemap.Reset();
        }

        LastScanElapsed = elapsed;
        LastScanParallelism = Math.Max(1, notes.Parallelism);
        LastScanNotes = notes with { UsnLostMarks = usnLostMarks, UsnLostMarksReceipt = default };
        _performance.ReportRun(Summary.Apply(result, elapsed, traversal, node.Drive, notes));
        HasResult = true;
        Duplicates.Clear();

        Marks.RecountMarkedAfterScan(node, transferred);

        _logger.ScanCompleted(
            result.AbsolutePath,
            result.TotalSize,
            result.TotalFileCount,
            result.TotalDirectoryCount,
            (long)elapsed.TotalMilliseconds);

        if (traversal is { FailedDirectories: > 0 } unread)
        {
            _logger.ScanDirectoriesUnread(result.AbsolutePath, unread.FailedDirectories, AdminElevation.IsElevated);
        }

        if (notes.HasDrops)
        {
            _notifier.Notify(
                Strings.Scan_Automation_IncompletePrefix
                + ScanDropNote.Explain(notes.DroppedObjects, notes.DroppedBytes, notes.UnknownSizeFiles, notes.PartialRecords),
                StatusSeverity.Warning);
        }

        if (lost > 0)
        {
            _notifier.Notify(Strings.Format_Scan_Automation_LostMarks(lost), StatusSeverity.Warning);
        }

        return true;
    }

    internal SpaceBase? FindForAutomation(string path)
    {
        return ScanLookup.Find(Roots.Select(static root => root.Space).OfType<SpaceBase>(), path);
    }

    internal bool IsScanRoot(SpaceBase space)
    {
        return Roots.Any(root => ReferenceEquals(root.Space, space));
    }

    internal int MarkForAutomation(IReadOnlyList<SpaceBase> targets, bool mark)
    {
        var changed = 0;

        foreach (var space in targets)
        {
            if (mark)
            {
                if (space.IsDeleted)
                {
                    continue;
                }

                space.Delete();
            }
            else
            {
                if (!ScanTreeEditor.HasMarkedSelfOrChild(space))
                {
                    continue;
                }

                ScanNodeViewModel.RestoreRecursive(space);
            }

            changed++;
        }

        if (changed > 0)
        {
            foreach (var root in Roots)
            {
                root.RefreshMarks();
            }

            Marks.RecountMarked();
        }

        return changed;
    }

    internal long MarkedBytes()
    {
        return ScanTreeEditor.CollectMarked(Roots).Sum(static item => item.TotalSize);
    }

    long IScanAutomation.MarkedBytes()
    {
        return MarkedBytes();
    }

    Func<ScanExportModel>? IScanAutomation.CaptureExportBuilder(int depth, int entryLimit)
    {
        return CaptureExportBuilder(depth, entryLimit);
    }

    DirectorySpace? IScanAutomation.CaptureScanRoot()
    {
        return CurrentRoot;
    }

    SpaceBase? IScanAutomation.FindForAutomation(string path)
    {
        return FindForAutomation(path);
    }

    bool IScanAutomation.IsScanRoot(SpaceBase space)
    {
        return IsScanRoot(space);
    }

    ArchiveRequest IScanAutomation.CreateArchiveRequest(DirectorySpace dir, bool deleteOriginal)
    {
        return _archive.CreateArchiveRequest(dir, deleteOriginal);
    }

    int IScanAutomation.MarkForAutomation(IReadOnlyList<SpaceBase> targets, bool mark)
    {
        return MarkForAutomation(targets, mark);
    }

    void IScanAutomation.SelectPathForAutomation(string path, bool remember)
    {
        SelectPathForAutomation(path, remember);
    }

    void IScanAutomation.ReleaseBeforeScan(string path)
    {
        ReleaseBeforeScan(new(path));
    }

    void IScanAutomation.ApplyScanResult(DirectorySpace result, TimeSpan elapsed, PerformanceTraversal? traversal, ScanNotes notes)
    {
        ApplyScanResult(result, elapsed, traversal, notes);
    }

    void IScanAutomation.ApplyScanResult(
        DirectorySpace result,
        TimeSpan elapsed,
        PerformanceTraversal? traversal,
        ScanNotes notes,
        DriveCapacity? driveCapacity)
    {
        ApplyScanResult(result, elapsed, traversal, notes, driveCapacity);
    }

    bool IScanAutomation.TryApplyScanResult(
        DirectorySpace result,
        TimeSpan elapsed,
        PerformanceTraversal? traversal,
        ScanNotes notes,
        DriveCapacity? driveCapacity)
    {
        if (!ApplyScanResultCore(result, elapsed, traversal, notes, driveCapacity))
        {
            return false;
        }

        ScheduleDriveLabelsReload();
        return true;
    }

    Task IScanAutomation.ReturnScanMemoryAsync(DirectorySpace result, bool usedMft, Action<string> reportPhase, CancellationToken cancellationToken)
    {
        return ReturnScanMemoryAsync(result, usedMft, reportPhase, cancellationToken);
    }

    Task IScanAutomation.ScanFromAutomationAsync(string path, CancellationToken cancellationToken)
    {
        return ScanFromAutomationAsync(path, cancellationToken);
    }

    Task<ArchiveOutcome> IScanAutomation.ArchiveFromAutomationAsync(DirectorySpace dir, ArchiveRequest request, CancellationToken cancellationToken)
    {
        return _archive.ArchiveFromAutomationAsync(dir, request, cancellationToken);
    }
}
