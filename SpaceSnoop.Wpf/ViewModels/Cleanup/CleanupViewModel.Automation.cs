namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

public sealed partial class CleanupViewModel
{
    private bool _automationBusy;

    bool ICleanupAutomation.IsBusy => IsBusy;

    bool ICleanupAutomation.IsModalBusy => _modals.HasActive;

    internal void ShowBusyForAutomation(IReadOnlyList<CleanupMeasurement> measured)
    {
        ResetForAutomation();
        _automationBusy = true;
        _measureCts = new();
        ProgressMax = Targets.Count;
        ProgressValue = Math.Min(measured.Count, Targets.Count);
        IsBusy = true;

        for (var index = 0; index < Targets.Count; index++)
        {
            if (index < measured.Count)
            {
                Targets[index].Apply(measured[index]);
                continue;
            }

            Targets[index].IsMeasuring = index == measured.Count;
        }

        UpdateTotals();
        StatusText = measured.Count < Targets.Count
            ? Strings.Format_Cleanup_Windows_MeasureProgress(measured.Count + 1, Targets.Count, Targets[measured.Count].Name)
            : Strings.Format_Cleanup_Windows_FoundTotal(SizeFormatter.Format(TotalBytes));
    }

    internal void ResetForAutomation()
    {
        ClearBusyForAutomation();
        BuildTargets();
        _loadedOnce = true;
    }

    internal void ClearBusyForAutomation()
    {
        if (IsBusy && !_automationBusy)
        {
            throw new InvalidOperationException(Strings.Cleanup_Auto_WaitBeforeInvoke);
        }

        _measureCts?.Cancel();
        _measureCts?.Dispose();
        _measureCts = null;
        _automationBusy = false;
        ProgressValue = 0;
        ProgressMax = 1;
        IsBusy = false;
        StatusText = null;

        foreach (var row in Targets)
        {
            row.IsMeasuring = false;
        }
    }

    async Task<CleanupOutcome> ICleanupAutomation.CleanFromAutomationAsync(
        IReadOnlyList<string> targetIds,
        CancellationToken cancellationToken)
    {
        var rows = SelectForAutomation(targetIds);

        if (await MeasureForAutomationAsync(rows, cancellationToken))
        {
            rows = SelectForAutomation(targetIds);

            if (await MeasureForAutomationAsync(rows, cancellationToken))
            {
                return new(
                    CleanupConsent.Stale,
                    0,
                    0,
                    0,
                    false,
                    false,
                    "File age threshold was changed during preparation – cleanup skipped, try again.");
            }
        }

        var ready = rows.Where(static row => row.CanClean).ToList();

        if (ready.Count == 0)
        {
            return new(CleanupConsent.Nothing, 0, 0, 0, false, false, "Nothing to clean: the specified targets are empty or unavailable.");
        }

        var bytes = ready.Sum(static row => row.SizeBytes);
        var files = ready.Sum(static row => row.Files);
        var confirm = CleanupConfirm.Build(ready, bytes, files, Strings.Cleanup_Auto_AgentRequested);

        _logger.CleanupRunRequested(ready.Count, bytes);

        var consent = await ConfirmForAutomationAsync(confirm, cancellationToken);

        if (consent != CleanupConsent.Granted)
        {
            _logger.CleanupRunDeclined(consent.ToString());

            return new(
                consent,
                0,
                0,
                0,
                false,
                false,
                consent switch
                {
                    CleanupConsent.Declined => "User declined cleanup.",
                    CleanupConsent.Busy => "Another dialog is open in the application window – confirmation cannot be shown.",
                    _ => "User did not respond to confirmation in time.",
                });
        }

        cancellationToken.ThrowIfCancellationRequested();

        var dialog = await RunConfirmedAsync(ready, bytes, files, cancellationToken, true);

        return new(
            CleanupConsent.Granted,
            dialog.FreedBytes,
            dialog.Deleted,
            dialog.Skipped,
            dialog.WasCancelled,
            dialog.HasFailure,
            dialog.HasFailure ? "Failed to complete cleanup" : dialog.DescribeAutomationOutcome());
    }

    private List<CleanupTargetViewModel> SelectForAutomation(IReadOnlyList<string> targetIds)
    {
        return Targets
            .Where(row => targetIds.Contains(row.Model.Id, StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    private async Task<bool> MeasureForAutomationAsync(IReadOnlyList<CleanupTargetViewModel> rows, CancellationToken cancellationToken)
    {
        IsBusy = true;

        try
        {
            foreach (var row in rows)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await MeasureRowAsync(row, cancellationToken);
            }
        }
        finally
        {
            IsBusy = false;
        }

        return ApplyPendingRebuild();
    }

    private async Task RunDialogForAutomationAsync(CleanupProgressDialogViewModel dialog)
    {
        var show = _dialogs.ShowAsync(dialog);
        var run = dialog.StartCommand.ExecuteAsync(null);

        if (await Task.WhenAny(show, run) == show)
        {
            dialog.RequestStop();
        }

        await run;

        dialog.CloseCommand.Execute(null);

        await show;
    }

    private async Task<CleanupConsent> ConfirmForAutomationAsync(ConfirmDialogViewModel confirm, CancellationToken cancellationToken)
    {
        if (_modals.HasActive)
        {
            return CleanupConsent.Busy;
        }

        var show = _dialogs.ShowAsync(confirm);

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(AppDefaults.McpConfirmTimeoutSeconds));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);

        var waiting = Task.Delay(Timeout.Infinite, linked.Token);
        bool closedByUs;
        bool accepted;

        try
        {
            closedByUs = await Task.WhenAny(show, waiting) != show;

            if (closedByUs)
            {
                confirm.ChooseCommand.Execute(confirm.Choices.First(static choice => choice.IsDismissive));
            }

            accepted = await show;
        }
        finally
        {
            await linked.CancelAsync();

            try
            {
                await waiting;
            }
            catch (OperationCanceledException)
            {
            }
        }

        if (!closedByUs)
        {
            return accepted ? CleanupConsent.Granted : CleanupConsent.Declined;
        }

        cancellationToken.ThrowIfCancellationRequested();

        return CleanupConsent.TimedOut;
    }
}
