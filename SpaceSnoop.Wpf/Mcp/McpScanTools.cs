using ModelContextProtocol;
using SpaceSnoop.Core.Export;
using System.Diagnostics;
using System.IO;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed partial class McpScanTools(
    IScanAutomation scan,
    ScanPreferences scanPreferences,
    ScanRunner runner,
    DuplicateFinder duplicates,
    McpPreferences preferences,
    ToastNotifier notifier,
    McpNavigator navigator,
    McpStateReader state,
    PerformanceOperations operations,
    NetworkDriveRestore networkDrives,
    ILogger logger)
{
    private static string BusyReason => "page is busy with an operation";
    private static string ScanBusyMessage => Strings.English.Mcp_Scan_Busy;
    private const string MarkTool = "mark_for_deletion";
    private static readonly TimeSpan NetworkDriveTimeout = TimeSpan.FromSeconds(AppDefaults.McpNetworkDriveTimeoutSeconds);

    public async Task<string> ScanAsync(string path, int depth, int entryLimit, bool show, CancellationToken cancellationToken)
    {
        path = path.Trim();
        depth = McpGuards.ClampDepth(depth);
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);

        logger.McpToolInvoked("scan_directory", string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\", depth {1}, max entries {2}, show in window {3}", path, depth, entryLimit, show));

        await networkDrives.WaitForPathAsync(path, NetworkDriveTimeout, cancellationToken).ConfigureAwait(false);
        path = McpGuards.ValidateScanPath(path, true);

        var parallelism = await scanPreferences.ResolveParallelismAsync(path).WaitAsync(cancellationToken).ConfigureAwait(false);
        var directory = new DirectoryInfo(path);
        var estimatedBytes = await Task.Run(() => ScanProgressViewModel.EstimateTotalBytes(directory), cancellationToken).ConfigureAwait(false);
        using var probe = new BackgroundScanProbe(
            operations,
            estimatedBytes,
            parallelism);

        try
        {
            probe.ReportPhase(Strings.English.Mcp_Scan_PhasePreparing);

            if (show)
            {
                McpDispatch.Run(() =>
                {
                    if (scan.IsScanning)
                    {
                        logger.McpToolRejected("scan_directory", BusyReason);
                        throw new McpException(ScanBusyMessage);
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                    scan.ReleaseBeforeScan(path);
                });
            }

            var phases = new ScanPhases();

            var (tree, model, run, notes, capacity) = await Task.Run(
                    () =>
                    {
                        probe.ReportPhase(Strings.English.Perf_AgentScan);
                        var outcome = runner.Run(
                            directory,
                            parallelism,
                            probe.Progress,
                            cancellationToken,
                            show ? MftUsnLostMarksMode.Peek : MftUsnLostMarksMode.None);

                        var walked = probe.Finish(false, outcome.Notes);
                        phases.WalkMs = (long)walked.Elapsed.TotalMilliseconds;

                        var stopwatch = Stopwatch.StartNew();
                        probe.ReportPhase(Strings.English.Mcp_Scan_PhaseExporting);

                        var options = new ScanExportOptions(
                            depth,
                            outcome.Notes.Parallelism > 1,
                            outcome.Notes.Parallelism,
                            outcome.Notes.Engine);

                        var built = ScanExport.Build(outcome.Root, directory.FullName, options, AppInfo.Version, entryLimit) with
                        {
                            Notes = ScanExportNotes.From(
                                outcome.Notes.ExtraNameBytes,
                                outcome.Notes.DroppedObjects,
                                outcome.Notes.DroppedBytes,
                                outcome.Notes.UnknownSizeFiles,
                                outcome.Notes.PartialRecords),
                        };

                        phases.ExportMs = stopwatch.ElapsedMilliseconds;
                        var driveCapacity = show ? DriveCapacity.TryRead(outcome.Root.AbsolutePath) : null;

                        return (outcome.Root, built, walked, outcome.Notes, driveCapacity);
                    },
                    cancellationToken)
                .ConfigureAwait(false);

            if (show)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var stopwatch = Stopwatch.StartNew();
                probe.ReportPhase(Strings.English.Mcp_Scan_PhaseShowing);

                var applied = McpDispatch.Run(() =>
                {
                    if (scan.IsScanning)
                    {
                        logger.McpToolRejected("scan_directory", "page became busy while scan was running");
                        throw new McpException(Strings.English.Mcp_Scan_BusyMidScan);
                    }

                    var ok = scan.TryApplyScanResult(tree, run.Elapsed, run.Traversal, notes, capacity);

                    if (ok)
                    {
                        scan.SelectPathForAutomation(tree.AbsolutePath);
                        navigator.DeferOrNavigate(SectionKey.Scan);
                        notifier.Notify(Strings.Format_Mcp_Scan_ShownToast(tree.AbsolutePath, tree.TotalSizeText));
                    }

                    return ok;
                });

                phases.ApplyMs = stopwatch.ElapsedMilliseconds;

                if (applied)
                {
                    await operations.FlushFramesAsync().ConfigureAwait(false);
                    await McpDispatch.Run(() => scan.ReturnScanMemoryAsync(tree, notes.UsedMft && !notes.UsedUsn, probe.ReportPhase, cancellationToken)).ConfigureAwait(false);
                }
            }

            probe.ReportPhase(Strings.English.Mcp_Scan_PhaseSerializing);
            var serializing = Stopwatch.StartNew();
            var json = ScanExport.ToJson(model);
            phases.JsonMs = serializing.ElapsedMilliseconds;

            logger.McpScanPhases(phases.WalkMs, phases.ExportMs, phases.JsonMs, phases.ApplyMs, json.Length);

            return json;
        }
        finally
        {
            await probe.CompleteMeasurementAsync().ConfigureAwait(false);
        }
    }

    public Task<string> GetCurrentScanAsync(int depth, int entryLimit, CancellationToken cancellationToken)
    {
        depth = McpGuards.ClampDepth(depth);
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);

        logger.McpToolInvoked("get_current_scan", string.Format(System.Globalization.CultureInfo.InvariantCulture, "depth {0}, max entries {1}", depth, entryLimit));

        var build = McpDispatch.Run(() => scan.CaptureExportBuilder(depth, entryLimit));

        if (build is null)
        {
            throw new McpException(Strings.English.Mcp_Scan_NoCurrentScan);
        }

        return BuildScanJsonAsync(build, cancellationToken);
    }

    public async Task<string> FindDuplicatesAsync(long minSize, int entryLimit, CancellationToken cancellationToken)
    {
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);
        minSize = Math.Max(1, minSize);

        logger.McpToolInvoked("find_duplicates", string.Format(System.Globalization.CultureInfo.InvariantCulture, "threshold {0} B, max entries {1}", minSize, entryLimit));

        var root = McpDispatch.Run(scan.CaptureScanRoot)
            ?? throw new McpException(Strings.English.Mcp_Scan_NoScanForDupes);

        var parallelism = await scanPreferences.ResolveParallelismAsync(root.AbsolutePath).WaitAsync(cancellationToken).ConfigureAwait(false);

        var options = DuplicateOptions.Default with
        {
            MinSize = minSize,
            MaxParallelism = parallelism,
            GroupLimit = entryLimit,
            MemberLimit = entryLimit,
        };

        var report = await duplicates.FindAsync(root, options, null, cancellationToken).ConfigureAwait(false);

        return McpFormat.Serialize(DescribeDuplicates(root.AbsolutePath, minSize, report));
    }

    public async Task<string> OpenScanAsync(string? path, bool start, CancellationToken cancellationToken)
    {
        logger.McpToolInvoked("open_scan", string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\", start scan {1}", path ?? "current", start));

        var candidate = string.Empty;

        if (!string.IsNullOrWhiteSpace(path))
        {
            candidate = path.Trim();
        }
        else if (start)
        {
            candidate = McpDispatch.Run(() => scan.SelectedDrive.Trim());
        }

        if (candidate.Length > 0)
        {
            await networkDrives.WaitForPathAsync(candidate, NetworkDriveTimeout, cancellationToken).ConfigureAwait(false);
        }

        var run = McpDispatch.Run(() => PrepareScanNavigation(path, start, cancellationToken));

        if (run.Run is not null)
        {
            await run.Run.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return McpDispatch.Run(() => McpFormat.Serialize(
            new McpScanNavigation(
                navigator.CurrentSectionKey ?? SectionKey.Scan,
                state.ReadScanState(),
                McpFormat.DescribeDeferredNavigation(run.Deferred))));
    }

    public string MarkForDeletion(IReadOnlyList<string> paths, bool mark)
    {
        McpGuards.RequireMutations(preferences, logger, MarkTool);

        List<string> wanted = [.. paths.Where(static path => path is not null).Select(static path => path.Trim()).Where(static path => path.Length > 0)];

        logger.McpToolInvoked(MarkTool, string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} paths, mark {1}", wanted.Count, mark));

        if (wanted.Count == 0)
        {
            throw new McpException(Strings.English.Mcp_Scan_EmptyPaths);
        }

        if (wanted.Count > AppDefaults.McpEntryLimitMax)
        {
            throw new McpException(Strings.English.Format_Mcp_Scan_TooManyPaths(AppDefaults.McpEntryLimitMax));
        }

        return McpDispatch.Run(() => MarkOnScanPage(wanted, mark));
    }

    internal static McpDuplicates DescribeDuplicates(string root, long minSize, DuplicateReport report)
    {
        return new(
            root,
            minSize,
            report.Examined,
            report.Groups.Count,
            report.OmittedGroups,
            report.ReclaimableBytes,
            SizeFormatter.FormatEnglish(report.ReclaimableBytes),
            report.UnreadableDirectories,
            report.Errors.Count,
            [
                .. report.Groups.Select(static x => new McpDuplicateGroup(
                    x.Size,
                    SizeFormatter.FormatEnglish(x.Size),
                    x.Members.Count,
                    x.DistinctFiles,
                    x.ReclaimableBytes,
                    SizeFormatter.FormatEnglish(x.ReclaimableBytes),
                    x.OmittedMembers,
                    [.. x.Members.Select(static member => new McpDuplicateMember(member.Path, member.Kind, member.ReclaimsSpace))])),
            ]);
    }

    private static async Task<string> BuildScanJsonAsync(Func<ScanExportModel> build, CancellationToken cancellationToken)
    {
        var model = await Task.Run(build, cancellationToken).ConfigureAwait(false);

        return ScanExport.ToJson(model);
    }

    private (Task? Run, bool Deferred) PrepareScanNavigation(string? path, bool start, CancellationToken cancellationToken)
    {
        if (scan.IsScanning)
        {
            logger.McpToolRejected("open_scan", BusyReason);
            throw new McpException(ScanBusyMessage);
        }

        var explicitPath = !string.IsNullOrWhiteSpace(path);
        var target = explicitPath ? path!.Trim() : scan.SelectedDrive.Trim();

        if (start || explicitPath)
        {
            target = McpGuards.ValidateScanPath(target, start);
        }

        if (target.Length > 0)
        {
            scan.SelectPathForAutomation(target, remember: false);
        }

        var deferred = navigator.DeferOrNavigate(SectionKey.Scan);

        notifier.Notify(
            (start, deferred) switch
            {
                (true, _) => Strings.Format_Mcp_Scan_StartedToast(target),
                (false, true) => Strings.Mcp_Scan_PreparedToast,
                _ => Strings.Mcp_Scan_OpenedToast,
            });

        return (start ? scan.ScanFromAutomationAsync(target, cancellationToken) : null, deferred);
    }

    private string MarkOnScanPage(IReadOnlyList<string> paths, bool mark)
    {
        if (!scan.HasResult)
        {
            throw new McpException(Strings.English.Mcp_Scan_NoScanToMark);
        }

        if (scan.IsScanning)
        {
            logger.McpToolRejected(MarkTool, BusyReason);
            throw new McpException(ScanBusyMessage);
        }

        var (targets, missing, rejected) = CollectMarkTargets(paths, mark);
        var changed = scan.MarkForAutomation(targets, mark);

        if (changed > 0)
        {
            logger.McpMutationRequested(
                MarkTool,
                string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1}, total marked {2}", (mark ? "marked" : "unmarked"), changed, scan.MarkedCount));

            notifier.Notify(
                mark
                    ? Strings.Format_Mcp_Scan_MarkedToast(changed, SizeFormatter.Format(scan.MarkedBytes()))
                    : Strings.Format_Mcp_Scan_UnmarkedToast(changed),
                StatusSeverity.Warning);
        }

        return McpFormat.Serialize(
            new McpMarkResult(
                changed,
                missing,
                rejected,
                rejected.Count == 0 ? null : Strings.English.Mcp_Scan_RootMarkRefusal,
                scan.MarkedCount,
                SizeFormatter.FormatEnglish(scan.MarkedBytes()),
                state.ReadScanState()));
    }

    private (List<SpaceBase> Targets, List<string> Missing, List<string> Rejected) CollectMarkTargets(IReadOnlyList<string> paths, bool mark)
    {
        List<SpaceBase> targets = [];
        List<string> missing = [];
        List<string> rejected = [];

        foreach (var path in paths.Select(static path => path.Trim()).Where(static path => path.Length > 0))
        {
            if (scan.FindForAutomation(path) is not { } space)
            {
                missing.Add(path);
            }
            else if (mark && scan.IsScanRoot(space))
            {
                rejected.Add(path);
            }
            else
            {
                targets.Add(space);
            }
        }

        return (targets, missing, rejected);
    }

    private sealed class ScanPhases
    {
        public long WalkMs { get; set; }

        public long ExportMs { get; set; }

        public long JsonMs { get; set; }

        public long ApplyMs { get; set; }
    }
}
