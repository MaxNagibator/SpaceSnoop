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

        logger.McpToolInvoked("compare_directories", $"«{left}» → «{right}», режим {request.Mode}, записей до {entryLimit}");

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
        logger.McpToolInvoked("get_current_comparison", $"записей до {entryLimit}");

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
        logger.McpToolInvoked("open_sync", $"«{left ?? "как есть"}» → «{right ?? "как есть"}», режим {mode?.ToString() ?? "как есть"}, сравнение {compare}");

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
                    : $"Параметры {string.Join(", ", comparison.Ignored)} не применены: изменяющие операции выключены в настройках приложения.")));
    }

    public async Task<string> SyncCurrentAsync(bool dryRun, int entryLimit, CancellationToken cancellationToken)
    {
        entryLimit = McpGuards.ClampEntryLimit(entryLimit);

        if (dryRun)
        {
            logger.McpToolInvoked("sync_current", $"план, записей до {entryLimit}");

            var captured = McpDispatch.Run(() => (Plan: sync.CapturePlanBuilder(entryLimit), Freshness: sync.PlanFreshness));

            if (captured.Plan is null)
            {
                throw new McpException("На странице «Синхронизация» сравнение ещё не выполнялось. Запустите open_sync с compare=true или compare_directories.");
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
                logger.McpToolRejected("sync_current", "на сетевом хранилище нет корзины Windows, а план содержит удаление");

                throw new McpException("Синхронизация через MCP отклонена: на сетевом хранилище нет корзины Windows, а план содержит удаление.");
            }

            var run = McpDispatch.Run(() =>
            {
                EnsureSyncReady();
                logger.McpMutationRequested("sync_current", $"«{sync.LeftPath}» → «{sync.RightPath}», режим {sync.Mode}, зеркало {sync.Mirror}");
                notifier.Notify("Агент запустил синхронизацию", StatusSeverity.Warning);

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
            throw new McpException(
                "Синхронизация не доведена до конца: операция отменена или сравнение сброшено. Часть файлов могла быть уже перенесена – сравните каталоги заново.");
        }

        var report = outcome.Report;

        return McpDispatch.Run(() => McpFormat.Serialize(
            new McpSyncResult(
                report.CopiedCount,
                report.DeletedCount,
                report.SuccessCount,
                Math.Round(outcome.Elapsed.TotalSeconds, 2),
                report.CopiedBytes,
                SizeFormatter.Format(report.CopiedBytes),
                outcome.Verify,
                McpFormat.DescribeVerifyState(outcome.Verify, report.Errors.Count),
                report.Errors.Count,
                report.Mismatches.Count,
                Math.Max(0, report.Errors.Count - entryLimit),
                Math.Max(0, report.Mismatches.Count - entryLimit),
                [.. report.Errors.Take(entryLimit)],
                [.. report.Mismatches.Take(entryLimit)],
                sync.SummaryText,
                state.ReadSyncState(),
                report.Cancelled)));
    }

    private void EnsureSyncReady()
    {
        if (!sync.HasComparison)
        {
            throw new McpException("Сначала выполните сравнение: open_sync с compare=true.");
        }

        if (sync.IsBusy)
        {
            throw new McpException("Страница «Синхронизация» сейчас занята другой операцией.");
        }

        if (sync.HasPendingConflicts)
        {
            throw new McpException("Есть неразрешённые спорные элементы – разрешите их в приложении.");
        }

        if (sync.PlanFreshness != SyncPlanFreshness.Fresh)
        {
            logger.McpToolRejected("sync_current", "план уже исполнен");

            throw new McpException("План уже исполнен – выполните сравнение заново: open_sync с compare=true.");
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
            throw new McpException("На странице «Синхронизация» сравнение ещё не выполнялось. Запустите open_sync с compare=true или compare_directories.");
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
            logger.McpToolRejected("open_sync", "страница занята операцией");
            throw new McpException("Страница «Синхронизация» сейчас занята другой операцией.");
        }

        ApplySyncPaths(targetLeft, targetRight, targetMode, exclusions);
        var ignored = ApplyGuardedSyncParameters(winner, mirror);

        var deferred = navigator.DeferOrNavigate(SectionKey.Sync);

        notifier.Notify(
            (compare, deferred) switch
            {
                (true, _) => $"Агент запустил сравнение: {targetLeft} → {targetRight}",
                (false, true) => "Агент подготовил страницу «Синхронизация»",
                _ => "Агент открыл страницу «Синхронизация»",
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
            logger.McpToolRejected("open_sync", $"параметры {string.Join(", ", ignored)} требуют разрешённых изменяющих операций");
        }

        return ignored;
    }
}
