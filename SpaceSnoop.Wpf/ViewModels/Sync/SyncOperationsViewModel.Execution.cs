using System.Diagnostics;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

public sealed partial class SyncOperationsViewModel
{
    [RelayCommand(CanExecute = nameof(CanSync))]
    private async Task SyncAsync()
    {
        if (Result is null)
        {
            return;
        }

        if (_planState.RefusalMessage is { } refusal)
        {
            _dialogs.Warning(LocalizationSource.Instance.Get("Sync.Op.SyncTitle"), refusal);
            return;
        }

        if (Result.HasPendingResolution())
        {
            _dialogs.Warning(LocalizationSource.Instance.Get("Sync.Op.PendingTitle"), LocalizationSource.Instance.Get("Sync.Op.PendingMessage"));
            return;
        }

        var hashes = new ConfirmChoice(LocalizationSource.Instance.Get("Sync.Op.CheckHashes"), ConfirmChoiceKind.Secondary);

        while (true)
        {
            if (Result is not { } current)
            {
                return;
            }

            var recycleOverwritten = _settings.GetBool(SettingsKeys.SyncRecycleOverwritten, AppDefaults.SyncRecycleOverwrittenDefault);
            var confirmation = await _ledger.BuildSyncConfirmationAsync(current, hashes, recycleOverwritten);

            if (confirmation is not { } confirmedPlan || !ReferenceEquals(Result, current))
            {
                return;
            }

            var shown = current.CountPlannedActions();

            if (!await _dialogs.ShowAsync(confirmedPlan.Dialog))
            {
                return;
            }

            if (_session.IsBusy || !ReferenceEquals(Result, current) || current.CountPlannedActions() != shown)
            {
                return;
            }

            if (!ReferenceEquals(confirmedPlan.Dialog.Chosen, hashes))
            {
                await ExecuteSyncAsync(true, recycleOverwritten, confirmedPlan.WarnsPermanentNetworkDelete, CancellationToken.None);
                return;
            }

            await HashCommand.ExecuteAsync(null);

            if (!_ledger.HasActionableChanges() || Result is not { } hashed || hashed.HasPendingResolution())
            {
                return;
            }
        }
    }

    private async Task<SyncRunResult?> ExecuteSyncAsync(
        bool interactive,
        bool recycleOverwritten,
        bool allowPermanentNetworkDelete,
        CancellationToken external)
    {
        if (Result is null)
        {
            return null;
        }

        if (_planState.RefusalMessage is { } refusal)
        {
            if (interactive)
            {
                _dialogs.Warning(LocalizationSource.Instance.Get("Sync.Op.SyncTitle"), refusal);
                return null;
            }

            throw new SyncPlanStaleException(refusal);
        }

        var result = Result;
        var planned = _ledger.CurrentPlan;
        var stopwatch = Stopwatch.StartNew();

        _logger.SyncStarted(_setup.CurrentMode);

        var verify = _setup.Verify;

        var request = new ExecuteSyncRequest(
            result,
            SyncConflictPolicy.None,
            interactive ? SyncDeleteUi.Interactive : SyncDeleteUi.Silent,
            verify,
            recycleOverwritten,
            AllowPermanentNetworkDelete: allowPermanentNetworkDelete);

        string? automationError = null;
        var report = await _session.RunAsync(
            LocalizationSource.Instance.Get("Sync.Op.SyncCaption"),
            (token, progress) => _sync.Execute(request, token, progress),
            planned.Total,
            external,
            planned.CopyBytes,
            true,
            ex => FormatUncError(ex, result.LeftPath, result.RightPath),
            onError: interactive ? null : message => automationError = message);

        stopwatch.Stop();

        var cancelled = _session.LastOperationCancelled || external.IsCancellationRequested || report?.Cancelled == true;

        if (cancelled)
        {
            report?.MarkCancelled();
        }

        var afterSync = _planState.AfterSync(report, cancelled);
        var same = ReferenceEquals(Result, result);

        if (same
            || (Result is { } replaced
                && await Task.Run(() => SharesRoot(replaced, result), CancellationToken.None)
                && ReferenceEquals(Result, replaced)))
        {
            ApplyPlanState(afterSync);
        }

        if (report is null)
        {
            if (afterSync.RefusalMessage is { } interrupted)
            {
                _notifier.Notify(interrupted, StatusSeverity.Warning);
            }

            DiscardComparisonIfInputChanged();
            if (automationError is not null)
            {
                external.ThrowIfCancellationRequested();
                throw new SyncPlanStaleException($"{automationError} {afterSync.RefusalMessage}");
            }

            return null;
        }

        var verifyState = SyncPlanNarrative.ResolveVerify(verify, report);

        if (same)
        {
            LastSyncElapsed = stopwatch.Elapsed;
            LastVerifyState = verifyState;
        }

        _logger.SyncFinished(report.SuccessCount, report.Errors.Count, (long)stopwatch.Elapsed.TotalMilliseconds);

        if (verify)
        {
            _logger.SyncVerified(report.Applied.Count, report.Mismatches.Count);
        }

        SyncLog.AppendSafe(interactive ? SyncLogOrigin.Manual : SyncLogOrigin.Mcp, null, report, verifyState, _logger);

        if (same)
        {
            LastReport = report;
            Outcomes = SyncOutcomes.Build(result, report.Errors, report.Mismatches);
            RaiseComparisonChanged(SyncComparisonChange.Applied);
        }

        RaiseProfileRun(null, report, (long)stopwatch.Elapsed.TotalMilliseconds, verifyState);
        await ReadGitStateAsync();

        var verifyText = SyncPlanNarrative.DescribeVerify(verifyState, report.Mismatches.Count);
        var volumeText = report.CopiedBytes > 0
            ? LocalizationSource.Instance.Format("Sync.Op.CopiedVolume", SizeFormatter.Format(report.CopiedBytes))
            : string.Empty;
        var rateText = SyncSessionViewModel.DescribeRate(LocalizationSource.Instance.Get("Sync.Op.OperationName"), report, stopwatch.Elapsed);
        var staleText = _planState.RefusalMessage is { } refused ? $" {refused}" : string.Empty;
        var head = LocalizationSource.Instance.Get(report.Cancelled ? "Sync.Op.CancelledHead" : "Sync.Op.DoneHead");
        Report(LocalizationSource.Instance.Format(
            "Sync.Op.SyncSummary",
            head,
            stopwatch.Elapsed.TotalSeconds.ToString("F2", CoreLoc.CurrentCulture),
            volumeText,
            rateText,
            report.SuccessCount.ToString("N0"),
            report.Errors.Count.ToString("N0"),
            verifyText,
            staleText));

        var (toastMessage, toastSeverity) = SyncOutcomeNarrative.DescribeToast(report);
        _notifier.Notify(toastMessage, toastSeverity);

        if (interactive && SyncOutcomeNarrative.DescribeProblems(report) is { } problem)
        {
            _dialogs.Warning(problem.Title, problem.Message);
        }

        DiscardComparisonIfInputChanged();
        return new(report, stopwatch.Elapsed, verifyState);
    }

    private static string FormatUncError(Exception exception, string leftPath, string rightPath)
    {
        if (UncPath.IsUnc(leftPath))
        {
            return NetworkErrorText.Describe(exception, leftPath, AdminElevation.IsElevated);
        }

        return UncPath.IsUnc(rightPath)
            ? NetworkErrorText.Describe(exception, rightPath, AdminElevation.IsElevated)
            : exception.Message;
    }

    private static bool SharesRoot(ComparisonResult comparison, ComparisonResult synced)
    {
        return SyncRoots.Overlap(comparison.LeftPath, synced.LeftPath)
            || SyncRoots.Overlap(comparison.LeftPath, synced.RightPath)
            || SyncRoots.Overlap(comparison.RightPath, synced.LeftPath)
            || SyncRoots.Overlap(comparison.RightPath, synced.RightPath);
    }
}
