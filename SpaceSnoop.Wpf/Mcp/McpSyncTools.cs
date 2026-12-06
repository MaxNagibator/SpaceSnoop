using ModelContextProtocol;
using SpaceSnoop.Core.Export;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed class McpSyncTools(
    ISyncAutomation sync,
    CompareDirectoriesUseCase compareUseCase,
    McpPreferences preferences,
    ToastNotifier notifier,
    McpNavigator navigator,
    McpStateReader state,
    ILogger logger)
{
    public async Task<string> CompareAsync(
        CompareDirectoriesRequest request,
        int entryLimit,
        CancellationToken cancellationToken)
    {
        var left = request.LeftPath.Trim();
        var right = request.RightPath.Trim();
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);

        logger.McpToolInvoked("compare_directories", string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\" -> \"{1}\", mode {2}, max entries {3}", left, right, request.Mode, entryLimit));

        McpGuards.Validate(left, right, request.Mode);

        var patterns = request.Exclusions.Trim();
        request = request with
        {
            LeftPath = left,
            RightPath = right,
            Exclusions = patterns,
        };

        var model = await Task.Run(
                () =>
                {
                    var result = compareUseCase.Execute(request, cancellationToken);

                    return ComparisonExport.Build(result, new(request.Mode, request.Winner, request.Mirror, patterns), AppInfo.Version, entryLimit);
                },
                cancellationToken)
            .ConfigureAwait(false);

        return ComparisonExport.ToJson(model);
    }

    public Task<string> GetCurrentComparisonAsync(int entryLimit, CancellationToken cancellationToken)
    {
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);
        logger.McpToolInvoked("get_current_comparison", string.Format(System.Globalization.CultureInfo.InvariantCulture, "max entries {0}", entryLimit));

        return ExportCurrentAsync(entryLimit, cancellationToken);
    }

    public async Task<string> OpenSyncAsync(
        string? left,
        string? right,
        SyncMode? mode,
        SyncWinner? winner,
        bool? mirror,
        string? exclusions,
        bool compare,
        CancellationToken cancellationToken)
    {
        logger.McpToolInvoked(
            "open_sync",
            string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\" -> \"{1}\", mode {2}, compare {3}", left ?? "current",
                right ?? "current",
                mode?.ToString() ?? "current",
                compare));

        var target = McpDispatch.Run(() => (
            Left: string.IsNullOrWhiteSpace(left) ? sync.LeftPath.Trim() : left.Trim(),
            Right: string.IsNullOrWhiteSpace(right) ? sync.RightPath.Trim() : right.Trim(),
            Mode: mode ?? sync.Mode));

        if (compare)
        {
            McpGuards.Validate(target.Left, target.Right, target.Mode);
        }

        var comparison = McpDispatch.Run(() => PrepareSyncNavigation(target.Left, target.Right, target.Mode, winner, mirror, exclusions, compare, cancellationToken));

        if (comparison.Run is not null)
        {
            await comparison.Run.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }

        return McpDispatch.Run(() => McpFormat.Serialize(
            new McpNavigationResult(
                navigator.CurrentSectionKey ?? SectionKey.Sync,
                state.ReadSyncState(),
                McpFormat.DescribeDeferredNavigation(comparison.Deferred),
                comparison.Ignored.Count == 0
                    ? null
                    : string.Format(System.Globalization.CultureInfo.InvariantCulture, "Options {0} were not applied: mutating operations are disabled in application settings.", string.Join(", ", comparison.Ignored)))));
    }

    public async Task<string> SyncCurrentAsync(bool dryRun, int entryLimit, CancellationToken cancellationToken)
    {
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);

        if (dryRun)
        {
            logger.McpToolInvoked("sync_current", string.Format(System.Globalization.CultureInfo.InvariantCulture, "dry-run, max entries {0}", entryLimit));

            var captured = McpDispatch.Run(() => (Plan: sync.CapturePlanBuilder(entryLimit), Freshness: sync.PlanFreshness));

            if (captured.Plan is null)
            {
                throw new McpException("No comparison has been run on the Sync page yet. Run open_sync with compare=true or compare_directories.");
            }

            var model = await Task.Run(captured.Plan, cancellationToken).ConfigureAwait(false);

            return SyncPlanExport.ToJson(
                model with
                {
                    PlanFreshness = captured.Freshness.ToString(),
                });
        }

        McpGuards.RequireMutations(preferences, logger, "sync_current");

        SyncRunResult? outcome;

        try
        {
            var networkDeleteCheck = McpDispatch.Run(() =>
            {
                EnsureSyncReady();
                return sync.HasPermanentNetworkDeleteAsync(cancellationToken);
            });

            if (await networkDeleteCheck.ConfigureAwait(false))
            {
                logger.McpToolRejected("sync_current", "network share has no Windows Recycle Bin and plan includes deletion");

                throw new McpException("MCP sync rejected: the network share has no Windows Recycle Bin, and the plan contains deletions.");
            }

            var run = McpDispatch.Run(() =>
            {
                EnsureSyncReady();
                logger.McpMutationRequested("sync_current", string.Format(System.Globalization.CultureInfo.InvariantCulture, "\"{0}\" -> \"{1}\", mode {2}, mirror {3}", sync.LeftPath, sync.RightPath, sync.Mode, sync.Mirror));
                notifier.Notify(Strings.Mcp_Sync_StartedToast, StatusSeverity.Warning);

                return sync.SyncFromAutomationAsync(cancellationToken);
            });

            outcome = await run.ConfigureAwait(false);
        }
        catch (SyncPlanStaleException exception)
        {
            throw new McpException(exception.Message);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (outcome is null)
        {
            throw new McpException("Synchronization did not finish: operation was cancelled or the comparison was reset. Some files may already have been transferred – re-compare the folders.");
        }

        var report = outcome.Report;

        return McpDispatch.Run(() => McpFormat.Serialize(
            new McpSyncResult(
                report.CopiedCount,
                report.DeletedCount,
                report.SuccessCount,
                Math.Round(outcome.Elapsed.TotalSeconds, 2),
                report.CopiedBytes,
                SizeFormatter.FormatEnglish(report.CopiedBytes),
                outcome.Verify,
                McpFormat.DescribeVerifyState(outcome.Verify, report.Errors.Count),
                report.Errors.Count,
                report.Mismatches.Count,
                Math.Max(0, report.Errors.Count - entryLimit),
                Math.Max(0, report.Mismatches.Count - entryLimit),
                [.. report.Errors.Take(entryLimit)],
                [.. report.Mismatches.Take(entryLimit)],
                DescribeSummary(outcome),
                state.ReadSyncState(),
                report.Cancelled)));
    }

    private static string DescribeSummary(SyncRunResult outcome)
    {
        var report = outcome.Report;
        var head = report.Cancelled ? "Cancelled" : "Done";
        var volume = report.CopiedBytes > 0
            ? string.Format(System.Globalization.CultureInfo.InvariantCulture, " Copied: {0}.", SizeFormatter.FormatEnglish(report.CopiedBytes))
            : string.Empty;
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} in {1} s.{2}{3} Succeeded: {4}, errors: {5}{6}{7}", head, outcome.Elapsed.TotalSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
            volume, string.Empty, report.SuccessCount, report.Errors.Count, string.Empty, string.Empty);
    }

    private void EnsureSyncReady()
    {
        if (!sync.HasComparison)
        {
            throw new McpException("Run a comparison first: open_sync with compare=true.");
        }

        if (sync.IsBusy)
        {
            throw new McpException("The Sync page is currently busy with another operation.");
        }

        if (sync.HasPendingConflicts)
        {
            throw new McpException("There are unresolved conflicts – resolve them in the application.");
        }

        if (sync.PlanFreshness != SyncPlanFreshness.Fresh)
        {
            logger.McpToolRejected("sync_current", "plan already executed");

            throw new McpException("The plan has already been executed – re-run comparison: open_sync with compare=true.");
        }
    }

    private static async Task<string> BuildJsonAsync(Func<ComparisonExportModel> build, CancellationToken cancellationToken)
    {
        var model = await Task.Run(build, cancellationToken).ConfigureAwait(false);

        return ComparisonExport.ToJson(model);
    }

    private Task<string> ExportCurrentAsync(int entryLimit, CancellationToken cancellationToken)
    {
        var build = McpDispatch.Run(() => sync.CaptureExportBuilder(entryLimit));

        if (build is null)
        {
            throw new McpException("No comparison has been run on the Sync page yet. Run open_sync with compare=true or compare_directories.");
        }

        return BuildJsonAsync(build, cancellationToken);
    }

    private (Task? Run, bool Deferred, IReadOnlyList<string> Ignored) PrepareSyncNavigation(
        string targetLeft,
        string targetRight,
        SyncMode targetMode,
        SyncWinner? winner,
        bool? mirror,
        string? exclusions,
        bool compare,
        CancellationToken cancellationToken)
    {
        if (sync.IsBusy)
        {
            logger.McpToolRejected("open_sync", "page is busy with an operation");
            throw new McpException("The Sync page is currently busy with another operation.");
        }

        ApplySyncPaths(targetLeft, targetRight, targetMode, exclusions);
        var ignored = ApplyGuardedSyncParameters(winner, mirror);

        var deferred = navigator.DeferOrNavigate(SectionKey.Sync);

        notifier.Notify(
            (compare, deferred) switch
            {
                (true, _) => Strings.Format_Mcp_Sync_CompareToast(targetLeft, targetRight),
                (false, true) => Strings.Mcp_Sync_PreparedToast,
                _ => Strings.Mcp_Sync_OpenedToast,
            });

        return (compare ? sync.CompareFromAutomationAsync(cancellationToken) : null, deferred, ignored);
    }

    private void ApplySyncPaths(string left, string right, SyncMode mode, string? exclusions)
    {
        if (!string.Equals(sync.LeftPath, left, StringComparison.Ordinal))
        {
            sync.LeftPath = left;
        }

        if (!string.Equals(sync.RightPath, right, StringComparison.Ordinal))
        {
            sync.RightPath = right;
        }

        sync.Mode = mode;

        if (exclusions is not null)
        {
            sync.Exclusions = exclusions.Trim();
        }
    }

    private IReadOnlyList<string> ApplyGuardedSyncParameters(SyncWinner? winner, bool? mirror)
    {
        List<string> ignored = [];
        var allowed = preferences.AllowMutations;

        if (winner is { } side)
        {
            if (allowed)
            {
                sync.Winner = side;
            }
            else
            {
                ignored.Add("winner");
            }
        }

        if (mirror is { } enabled)
        {
            if (allowed)
            {
                sync.Mirror = enabled;
            }
            else
            {
                ignored.Add("mirror");
            }
        }

        if (ignored.Count > 0)
        {
            logger.McpToolRejected("open_sync", string.Format(System.Globalization.CultureInfo.InvariantCulture, "parameters {0} require mutations to be enabled", string.Join(", ", ignored)));
        }

        return ignored;
    }
}
