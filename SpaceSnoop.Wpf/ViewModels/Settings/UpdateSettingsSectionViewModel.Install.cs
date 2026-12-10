using KeepShell.Updates;
using KeepShell.Updates.Wpf;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed partial class UpdateSettingsSectionViewModel
{
    public void RequestCancelDownload()
    {
        CancellationTokenSource? cts;

        lock (_installLock)
        {
            if (_disposed)
            {
                return;
            }

            cts = _installCts;
        }

        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException exception)
            {
                _logger.UpdateDownloadTokenDisposed(exception);
            }
        }

        if (Coordinator.Stage == UpdateStage.Downloading)
        {
            _ = Coordinator.CancelPendingDownloadsAsync(CancellationToken.None);
        }
    }

    public async Task CancelInstallAsync(CancellationToken cancellationToken = default)
    {
        CancellationTokenSource? cts;
        Task? active;

        lock (_installLock)
        {
            if (_disposed)
            {
                return;
            }

            cts = _installCts;
            active = _activeInstallTask;
        }

        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException exception)
            {
                _logger.UpdateDownloadCancelTokenDisposed(exception);
            }
        }

        await Coordinator.CancelPendingDownloadsAsync(cancellationToken).ConfigureAwait(false);

        if (active is not null)
        {
            await active.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _settingsStore.Changed -= OnSettingsStoreChanged;

            CancellationTokenSource? cts;

            lock (_installLock)
            {
                if (_disposed)
                {
                    base.Dispose(disposing);
                    return;
                }

                _disposed = true;
                cts = _installCts;
            }

            if (cts is not null)
            {
                try
                {
                    cts.Cancel();
                }
                catch (ObjectDisposedException exception)
                {
                    _logger.UpdateDownloadClosingTokenDisposed(exception);
                }
            }
        }

        base.Dispose(disposing);
    }

    [RelayCommand]
    private async Task CancelDownloadAsync(CancellationToken cancellationToken)
    {
        await Coordinator.CancelPendingDownloadsAsync(cancellationToken).ConfigureAwait(true);
    }

    [RelayCommand(CanExecute = nameof(CanInstall))]
    private async Task InstallUpdateAsync()
    {
        var candidate = Candidate;
        var pending = Pending;

        var isPrepared = pending is not null
            && (candidate is null || string.Equals(pending.Version, candidate.Version.ToString(), StringComparison.Ordinal));

        if (!await ConfirmInstallAsync(candidate, pending, isPrepared).ConfigureAwait(true))
        {
            return;
        }

        if (isPrepared)
        {
            _isClosePending = true;
            UpdateBusyState();
            _lifetime.Shutdown();
            return;
        }

        await DownloadAndApplyAsync().ConfigureAwait(true);
    }

    private async Task<bool> ConfirmInstallAsync(UpdateCandidate? candidate, PendingUpdate? pending, bool isPrepared)
    {
        if (candidate is null)
        {
            return pending is not null && await _dialogs.ShowAsync(UpdatePresentation.ConfirmReady(pending)).ConfigureAwait(true);
        }

        var dialog = UpdateDetailsDialogViewModel.ForCandidate(candidate, Environment.CurrentVersion, UpdateDeliveryMode.SingleFileSwap, isPrepared);
        if (!await _dialogs.ShowAsync(dialog).ConfigureAwait(true))
        {
            return false;
        }

        if (dialog.ChosenAction == UpdateDetailsAction.OpenReleasePage)
        {
            _launcher.Open(candidate.NotesUrl);
            return false;
        }

        return dialog.ChosenAction == UpdateDetailsAction.Install;
    }

    private async Task DownloadAndApplyAsync()
    {
        using var installCts = new CancellationTokenSource();
        var token = installCts.Token;

        lock (_installLock)
        {
            if (_disposed)
            {
                return;
            }

            _installCts = installCts;
        }

        _isInstalling = true;
        UpdateBusyState();

        Task<bool>? downloadTask = null;

        try
        {
            downloadTask = Coordinator.DownloadAsync(token);

            lock (_installLock)
            {
                _activeInstallTask = downloadTask;
            }

            var succeeded = await downloadTask.ConfigureAwait(true);

            if (token.IsCancellationRequested || IsDisposed())
            {
                _isInstalling = false;
                UpdateBusyState();
                RefreshStatus();
                return;
            }

            if (!succeeded)
            {
                var error = Coordinator.Error ?? Strings.UpdateBanner_DownloadFailed;
                _isInstalling = false;
                UpdateBusyState();
                (StatusText, StatusSeverity) = (Strings.Format_Settings_Update_DownloadErrorStatus(error), StatusSeverity.Error);
                _dialogs.Error(Strings.UpdateBanner_ErrorTitle, error);
                return;
            }

            if (Coordinator.Pending is { } downloaded)
            {
                _logger.UpdateDownloaded(downloaded.StagedPath);
            }

            _isInstalling = false;
            _isClosePending = true;
            UpdateBusyState();
            _lifetime.Shutdown();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested || IsDisposed())
        {
            _isInstalling = false;
            UpdateBusyState();
            RefreshStatus();
        }
        catch (Exception exception)
        {
            _isInstalling = false;
            UpdateBusyState();
            (StatusText, StatusSeverity) = (Strings.Format_Settings_Update_DownloadErrorStatus(exception.Message), StatusSeverity.Error);
            _dialogs.Error(Strings.UpdateBanner_ErrorTitle, exception.Message);
        }
        finally
        {
            lock (_installLock)
            {
                if (ReferenceEquals(_installCts, installCts))
                {
                    _installCts = null;
                }

                if (ReferenceEquals(_activeInstallTask, downloadTask))
                {
                    _activeInstallTask = null;
                }
            }
        }
    }

    private bool CanInstall() => !IsBusy && Coordinator.IsUpdatable && (Candidate is not null || Pending is not null);

    private bool IsDisposed()
    {
        lock (_installLock)
        {
            return _disposed;
        }
    }
}
