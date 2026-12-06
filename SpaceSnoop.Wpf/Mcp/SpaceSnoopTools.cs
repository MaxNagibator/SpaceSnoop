using ModelContextProtocol;
using ModelContextProtocol.Server;
using SpaceSnoop.Core.Export;
using System.ComponentModel;
using System.IO;

namespace SpaceSnoop.Wpf.Mcp;

[McpServerToolType]
public sealed class SpaceSnoopTools
{
    private SpaceSnoopTools()
    {
    }

    [McpServerTool(Name = "get_app_state")]
    [Description("Current state of the running SpaceSnoop instance: version, elevation privileges, active page, Sync page settings, and counters from the latest comparison.")]
    public static string GetAppState(McpBridge bridge)
    {
        return bridge.Insight.GetState();
    }

    [McpServerTool(Name = "prepare_diagnostics")]
    [Description(
        "Prepares an immutable diagnostics bundle in memory without writing to disk. Returns captureId, snapshot timestamp, and manifest to review before save_diagnostics. Paths are anonymized by default; secrets are always stripped. Preparing again replaces the previous bundle. Saving requires user consent for diagnostics collection.")]
    public static string PrepareDiagnostics(
        DiagnosticsCaptureSession captures,
        [Description("Preserve full unmasked paths instead of anonymizing; only when explicitly requested by the user")]
        bool rawPaths = false)
    {
        return McpDispatch.Run(() => McpFormat.Serialize(captures.Prepare(rawPaths)));
    }

    [McpServerTool(Name = "save_diagnostics")]
    [Description(
        "Saves the exact bundle prepared by prepare_diagnostics into the standard diagnostics directory. Before calling, verify the shown manifest and user consent. Returns the output path and snapshot/save timestamps; reused or superseded captureId values are rejected. Opens no dialogs or Explorer, and modifies neither settings nor scan results.")]
    public static async Task<string> SaveDiagnosticsAsync(
        DiagnosticsCaptureSession captures,
        [Description("Identifier of the verified bundle returned by prepare_diagnostics")]
        string captureId)
    {
        try
        {
            var result = await Task.Run(() => captures.Save(captureId)).ConfigureAwait(false);
            return McpFormat.Serialize(result);
        }
        catch (Exception exception) when (exception is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            throw new McpException(exception.Message);
        }
    }

    [McpServerTool(Name = "list_profiles")]
    [Description("Scheduled sync profiles: paths, direction, winner, mirror, exclusions, cadence, and unavailability reason.")]
    public static Task<string> ListProfilesAsync(McpBridge bridge, CancellationToken cancellationToken = default)
    {
        return bridge.Insight.ListProfilesAsync(cancellationToken);
    }

    [McpServerTool(Name = "get_performance")]
    [Description(
        "Live health snapshot of the application: UI responsiveness, memory usage, GC collection counts, window frame smoothness, active operation throughput, and app start time. Scalars describe a short window of the last 20 samples (~10 s), while history is a separate timeline for the last few minutes showing exactly when spikes occurred. frame* fields span the whole monitoring session rather than the short sample window; at 60 Hz vsync a calm average is ~16.7 ms, and slowFrameCount counts frames over 50 ms. Frame timings are only recorded while the Diagnostics page is open or an operation is running, so frameCount = 0 means \"not measured\", not \"smooth\". workingSetPeakBytes is the session peak working set rather than the short window, answering peak memory usage and resetting alongside the window. Check snapshotAgeMs: if high, the UI thread is frozen and samples stopped updating regardless of apparent responsiveness. Instant and read-only – start here when investigating slowdowns.")]
    public static string GetPerformance(
        McpBridge bridge,
        [Description("Seconds of sample history to return: 0 omits history, max 300 seconds (retention cap)")]
        int historySeconds = 0,
        [Description(
            "Maximum history points to return, cap 240. If the window holds more samples, they are bucketed keeping the worst UI latency per bucket so spikes are never lost across the full window. Dropped/merged count is reported in folded")]
        int historyPoints = AppDefaults.PerformanceHistoryPointsDefault)
    {
        return bridge.Insight.GetPerformance(historySeconds, historyPoints);
    }

    [McpServerTool(Name = "list_drives")]
    [Description(
        "Machine drives: letter, label, file system, total, used, and free space. Responds instantly – use this before scanning a drive when investigating low disk space.")]
    public static string ListDrives(McpBridge bridge)
    {
        return bridge.Insight.ListDrives();
    }

    [McpServerTool(Name = "get_current_scan")]
    [Description(
        "Exports the scan tree currently open on the Scan page: largest subfolders and largest files. Recomputes nothing – returns a snapshot of what the user currently sees in the window.")]
    public static Task<string> GetCurrentScanAsync(
        McpBridge bridge,
        [Description("Maximum folder nesting depth to include")]
        int depth = ScanExport.DefaultDepth,
        [Description("Maximum entries to return per list (largest by size)")]
        int entryLimit = AppDefaults.McpEntryLimitDefault,
        CancellationToken cancellationToken = default)
    {
        return bridge.Scan.GetCurrentScanAsync(depth, entryLimit, cancellationToken);
    }

    [McpServerTool(Name = "open_scan")]
    [Description("Controls the app window: opens the Scan page, fills in the target path, and optionally starts scanning. Deletes nothing.")]
    public static Task<string> OpenScanAsync(
        McpBridge bridge,
        [Description("Folder or drive path; omit to keep current")]
        string? path = null,
        [Description("Start scanning immediately after opening the page")]
        bool scan = true,
        CancellationToken cancellationToken = default)
    {
        return bridge.Scan.OpenScanAsync(path, scan, cancellationToken);
    }

    [McpServerTool(Name = "capture_view")]
    [Description(
        "Captures the application window as a PNG and returns the file path so you can inspect the rendered UI visually. Modifies nothing except navigating to the requested page if provided. Dropdown popups, context menus, and tooltips live in separate windows and do not appear.")]
    public static string CaptureView(
        McpBridge bridge,
        [Description("Page key: scan, sync, overview, schedule, docker, chat, logs, about; omit to capture current page")]
        string? section = null,
        [Description("Element name (x:Name) inside the window; omit to capture the whole window")]
        string? element = null,
        [Description("Render scale factor: 1 for logical window size, 2 for double detail and 4x pixel size")]
        double scale = AppDefaults.ViewCaptureScaleDefault)
    {
        return bridge.Capture.CaptureView(section, element, scale);
    }

    [McpServerTool(Name = "docker_usage")]
    [Description(
        "Docker disk usage breakdown: images, containers, volumes, and build cache, including reclaimable space. Read-only – Docker cleanup is unavailable to the agent because it deletes permanently without Recycle Bin.")]
    public static Task<string> GetDockerUsageAsync(
        McpBridge bridge,
        [Description("Include individual objects (images, containers, volumes) rather than category totals only")]
        bool includeObjects = false,
        [Description("Maximum objects to return (largest by size)")]
        int entryLimit = AppDefaults.McpEntryLimitDefault,
        CancellationToken cancellationToken = default)
    {
        return bridge.Insight.GetDockerUsageAsync(includeObjects, entryLimit, cancellationToken);
    }

    [McpServerTool(Name = "cleanup_scan")]
    [Description(
        "Measures Windows cleanup targets from the Cleanup page: temp files, update caches, thumbnails, Prefetch, shader caches, crash dumps/error reports, and Recycle Bin. Read-only – deletes nothing; cleanup is triggered by the user in the UI. Two totals answer different questions and must not be added together: total* is everything found across measured targets, while reclaimable* is what cleanup would actually free. They diverge for unavailable targets (missing elevation, missing folder, or Windows.old requiring Windows Disk Cleanup), as explained by availabilityHint and cleanable. Directories obey the configured minimum file-age threshold so active files held by running processes are skipped; Recycle Bin ignores the age threshold. Omitting targets scans all categories and is slow on machines with Windows.old. Cleanup deletes permanently bypassing the Recycle Bin.")]
    public static Task<string> CleanupScanAsync(
        McpBridge bridge,
        [Description(
            "Target IDs (TempFiles, SystemTemp, WindowsUpdate, DeliveryOptimization, Prefetch, Thumbnails, DirectXShaderCache, GpuShaderCache, RecycleBin, ErrorReports, WindowsErrorReporting, LiveKernelReports, OldWindowsInstallation); omit to scan all targets")]
        string[]? targets = null,
        CancellationToken cancellationToken = default)
    {
        return bridge.Cleanup.ScanAsync(targets, cancellationToken);
    }

    [McpServerTool(Name = "cleanup_run")]
    [Description(
        "Cleans the specified Windows cleanup targets. Deletion is permanent bypassing the Recycle Bin, so live execution requires interactive user confirmation: the app shows a modal confirmation dialog listing targets and sizes and waits up to 2 minutes. Cancellation, timeout, or a busy window returns an error rather than a clean report. dryRun=true (default) deletes nothing – it measures targets and returns a plan. Non-cleanable targets are omitted (see availabilityHint in cleanup_scan). Directory targets obey the file-age setting while Recycle Bin is emptied in full.")]
    public static Task<string> CleanupRunAsync(
        McpBridge bridge,
        [Description(
            "Target IDs (TempFiles, SystemTemp, WindowsUpdate, DeliveryOptimization, Prefetch, Thumbnails, DirectXShaderCache, GpuShaderCache, RecycleBin, ErrorReports, WindowsErrorReporting, LiveKernelReports); at least one is required")]
        string[] targets,
        [Description("Plan only: measure and preview what would be deleted without deleting anything")]
        bool dryRun = true,
        CancellationToken cancellationToken = default)
    {
        return bridge.Cleanup.RunAsync(targets, dryRun, cancellationToken);
    }

    [McpServerTool(Name = "scan_directory")]
    [Description(
        "Scans a folder or drive and returns space distribution: largest subfolders up to the given depth and largest files across the tree. Read-only – deletes nothing. With show=true the result replaces the tree on the Scan page so mark_for_deletion and archive_directory can act on it; without show it is an independent calculation unknown to the window. Two engines exist (see options.engine): \"directories\" walks folders and counts each hard link under every name, while \"mft\" reads NTFS $MFT directly and counts each file once (double-counted link bytes removed are in notes.extraNameBytes). Results may be partial and must be disclosed: notes.droppedObjects and notes.droppedBytes are entries omitted from the tree, and notes.partialRecords are incomplete records; always mention non-empty notes, noting that in \"mft\" mode notes apply to the entire volume even when scanning a subfolder.")]
    public static Task<string> ScanDirectoryAsync(
        McpBridge bridge,
        [Description("Folder or drive path, e.g. \"C:\\\" or \"C:\\Users\\Alice\"")]
        string path,
        [Description("Maximum folder nesting depth to list")]
        int depth = ScanExport.DefaultDepth,
        [Description("Maximum entries to return per list (largest by size)")]
        int entryLimit = AppDefaults.McpEntryLimitDefault,
        [Description("Display result in the app window, replacing the tree currently on the Scan page")]
        bool show = false,
        CancellationToken cancellationToken = default)
    {
        return bridge.Scan.ScanAsync(path, depth, entryLimit, show, cancellationToken);
    }

    [McpServerTool(Name = "compare_directories")]
    [Description(
        "Compares two folders and returns a machine-readable diff summary (totals, folder breakdown, and file list with diff reasons). Does not touch the UI and neither copies nor deletes anything.")]
    public static Task<string> CompareDirectoriesAsync(
        McpBridge bridge,
        [Description("Left folder path")]
        string left,
        [Description("Right folder path")]
        string right,
        [Description("Direction: LeftToRight, RightToLeft, or Bidirectional")]
        SyncMode mode = SyncMode.LeftToRight,
        [Description("Winner in bidirectional mode: Newest, Left, or Right")]
        SyncWinner winner = SyncWinner.Newest,
        [Description("Mirror mode: delete files on destination that are missing on source")]
        bool mirror = false,
        [Description("Comma-separated exclusions, e.g. \"bin,obj,*.tmp\"")]
        string? exclusions = null,
        [Description("Maximum diff entries to return (largest by size)")]
        int entryLimit = AppDefaults.McpEntryLimitDefault,
        CancellationToken cancellationToken = default)
    {
        return bridge.Sync.CompareAsync(new(left, right, exclusions ?? string.Empty, mode, winner, mirror), entryLimit, cancellationToken);
    }

    [McpServerTool(Name = "get_current_comparison")]
    [Description("Exports the comparison currently open on the Sync page, including Git status on both sides and the last sync outcome.")]
    public static Task<string> GetCurrentComparisonAsync(
        McpBridge bridge,
        [Description("Maximum diff entries to return (largest by size)")]
        int entryLimit = AppDefaults.McpEntryLimitDefault,
        CancellationToken cancellationToken = default)
    {
        return bridge.Sync.GetCurrentComparisonAsync(entryLimit, cancellationToken);
    }

    [McpServerTool(Name = "sync_current")]
    [Description(
        "Applies the comparison open on the Sync page: copies files and deletes extras to the Recycle Bin. With dryRun=true nothing executes – returns a compact plan with action counts, copy/delete totals, and largest affected paths (full comparison is returned by get_current_comparison). Real execution requires the \"Allow mutating operations\" setting to be enabled.")]
    public static Task<string> SyncCurrentAsync(
        McpBridge bridge,
        [Description("true – return plan only without making changes")]
        bool dryRun = true,
        [Description("Maximum largest paths to include in the plan")]
        int entryLimit = SyncPlanExport.DefaultEntryLimit,
        CancellationToken cancellationToken = default)
    {
        return bridge.Sync.SyncCurrentAsync(dryRun, entryLimit, cancellationToken);
    }

    [McpServerTool(Name = "archive_directory")]
    [Description(
        "Archives a folder from the open scan into a .zip beside it and optionally moves the original to the Recycle Bin after archive verification. With dryRun=true nothing is written – returns file count and total size plan. Real execution requires the \"Allow mutating operations\" setting to be enabled.")]
    public static Task<string> ArchiveDirectoryAsync(
        McpBridge bridge,
        [Description("Folder path; must reside inside the tree currently open on the Scan page")]
        string path,
        [Description("Move original folder to the Recycle Bin after successful archive verification")]
        bool deleteOriginal = false,
        [Description("true – return plan only without packing")]
        bool dryRun = true,
        CancellationToken cancellationToken = default)
    {
        return bridge.Scan.ArchiveDirectoryAsync(path, deleteOriginal, dryRun, cancellationToken);
    }

    [McpServerTool(Name = "mark_for_deletion")]
    [Description(
        "Marks folders and files in the open scan tree for deletion – identical to the node context menu \"Mark for deletion\". Deletes nothing itself: marks become visible in the tree and the user executes Recycle Bin deletion via \"Delete marked\". Requires the \"Allow mutating operations\" setting to be enabled.")]
    public static string MarkForDeletion(
        McpBridge bridge,
        [Description("Paths to folders and files inside the tree open on the Scan page")]
        string[] paths,
        [Description("true – mark, false – unmark including descendants")]
        bool mark = true)
    {
        return bridge.Scan.MarkForDeletion(paths, mark);
    }

    [McpServerTool(Name = "open_sync")]
    [Description(
        "Controls the app window: opens the Sync page, populates paths and options, and optionally starts comparison. Neither copies nor deletes files. Winner and mirror schedule destination deletions, so they only take effect when \"Allow mutating operations\" is enabled – otherwise they are ignored and the response reports that.")]
    public static Task<string> OpenSyncAsync(
        McpBridge bridge,
        [Description("Left folder path; omit to keep current")]
        string? left = null,
        [Description("Right folder path; omit to keep current")]
        string? right = null,
        [Description("Direction: LeftToRight, RightToLeft, or Bidirectional")]
        SyncMode? mode = null,
        [Description("Winner in bidirectional mode: Newest, Left, or Right")]
        SyncWinner? winner = null,
        [Description("Mirror mode: delete files on destination missing on source")]
        bool? mirror = null,
        [Description("Comma-separated exclusions")]
        string? exclusions = null,
        [Description("Run comparison immediately after opening the page")]
        bool compare = true,
        CancellationToken cancellationToken = default)
    {
        return bridge.Sync.OpenSyncAsync(left, right, mode, winner, mirror, exclusions, compare, cancellationToken);
    }
}
