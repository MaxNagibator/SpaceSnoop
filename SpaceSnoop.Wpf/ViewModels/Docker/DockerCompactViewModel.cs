using KeepShell.Services;
using MahApps.Metro.IconPacks;
using System.ComponentModel;
using System.IO;

namespace SpaceSnoop.Wpf.ViewModels.Docker;

public sealed partial class DockerCompactViewModel : ObservableObject
{
    private readonly DockerViewModel _owner;
    private readonly DockerService _docker;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger _logger;

    private CancellationTokenSource? _cts;
    private bool _cancellationAllowed;

    [ObservableProperty]
    private string _diskUsageText = LocalizationSource.Instance.Get("Docker.Compact.InitialStatus");

    private (string Path, DockerFileMetrics Metrics)? _lastUsage;
    private bool _hasMeasuredUsage;
    private bool _measureFailed;
    private string? _measureError;

    [ObservableProperty]
    private string? _diskPath;

    public bool CanCancel => _cts is not null && _cancellationAllowed;
    public bool IsElevated => _docker.IsElevated;

    internal DockerCompactViewModel(
        DockerViewModel owner,
        DockerService docker,
        IDialogService dialogs,
        IUiDispatcher uiDispatcher,
        ILogger logger)
    {
        _owner = owner;
        _docker = docker;
        _dialogs = dialogs;
        _uiDispatcher = uiDispatcher;
        _logger = logger;
    }

    internal async Task RefreshDiskUsageAsync()
    {
        try
        {
            var usage = await Task.Run(_docker.GetDataDiskUsage, CancellationToken.None);
            _uiDispatcher.Invoke(() =>
            {
                DiskPath = usage?.Path;
                _lastUsage = usage;
                _hasMeasuredUsage = true;
                _measureFailed = false;
                _measureError = null;
                UpdateDiskUsageText();
            });
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _uiDispatcher.Invoke(() =>
            {
                DiskPath = null;
                _lastUsage = null;
                _hasMeasuredUsage = true;
                _measureFailed = true;
                _measureError = exception.Message;
                UpdateDiskUsageText();
            });
        }
    }

    internal void RefreshLanguage()
    {
        UpdateDiskUsageText();
    }

    private void UpdateDiskUsageText()
    {
        if (!_hasMeasuredUsage)
        {
            DiskUsageText = LocalizationSource.Instance.Get("Docker.Compact.InitialStatus");
            return;
        }

        if (_measureFailed)
        {
            DiskUsageText = LocalizationSource.Instance.Format("Docker.Compact.MeasureFailed", _measureError);
            return;
        }

        if (_lastUsage is { } disk)
        {
            var allocated = SizeFormatter.Format(disk.Metrics.AllocatedBytes);
            var logical = SizeFormatter.Format(disk.Metrics.LogicalBytes);
            DiskUsageText = LocalizationSource.Instance.Format("Docker.Compact.MeasuredAllocated", allocated);
            if (allocated != logical)
            {
                DiskUsageText += LocalizationSource.Instance.Format("Docker.Compact.MeasuredLogical", logical);
            }
        }
        else
        {
            DiskUsageText = LocalizationSource.Instance.Get("Docker.Compact.VhdxNotFound");
        }
    }

    [RelayCommand(CanExecute = nameof(IsElevated))]
    private async Task Run()
    {
        if (!_owner.CanRun || !IsElevated)
        {
            return;
        }

        var confirm = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("Docker.Compact.DialogTitle"),
            PackIconLucideKind.Shrink,
            [
                LocalizationSource.Instance.Get("Docker.Compact.Line1"),
                LocalizationSource.Instance.Get("Docker.Compact.Line2"),
                LocalizationSource.Instance.Get("Docker.Compact.Line3"),
                LocalizationSource.Instance.Get("Docker.Compact.Line4"),
            ],
            [
                new(LocalizationSource.Instance.Get("Cleanup.Confirm.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Docker.Compact.Action"), ConfirmChoiceKind.Primary),
            ])
        {
            Warning = LocalizationSource.Instance.Get("Docker.Compact.Warning"),
        };

        if (!await _dialogs.ShowAsync(confirm))
        {
            return;
        }

        await RunCoreAsync();
    }

    [RelayCommand]
    private void Cancel()
    {
        _cts?.Cancel();
    }

    private async Task RunCoreAsync()
    {
        _cts = new();
        _cancellationAllowed = true;
        _owner.NotifyCancelChanged();
        _owner.IsBusy = true;
        _owner.StatusText = LocalizationSource.Instance.Get("Docker.Compact.Compacting");

        var run = new CompactRun(this);

        try
        {
            _logger.DockerCompactStarted();

            var result = await _docker.CompactAsync(_cts.Token, stageChanged: run.StageChanged);
            run.DockerStopped = result.DockerStopped;

            if (result.RequiresWslShutdownConfirmation)
            {
                if (await RetryWithFallbackAsync(run, result) is not { } retried)
                {
                    return;
                }

                result = retried;
                run.DockerStopped = result.DockerStopped;
            }

            Finish(run, result);
        }
        catch (OperationCanceledException)
        {
            _logger.DockerCompactCancelled();

            run.Settle(LocalizationSource.Instance.Get(
                run.DockerStopped ? "Docker.Compact.CancelledStopped" : "Docker.Compact.Cancelled"));
        }
        catch (Exception ex)
        {
            _logger.DockerCompactFailed(ex);
            _uiDispatcher.Invoke(() => _dialogs.Error(LocalizationSource.Instance.Get("Docker.Compact.DialogTitle"), ex.Message));

            run.Settle(LocalizationSource.Instance.Get(
                run.DockerStopped ? "Docker.Compact.FailedStopped" : "Docker.Compact.Failed"));
        }
        finally
        {
            _owner.IsBusy = false;
            _cancellationAllowed = false;
            _cts.Dispose();
            _cts = null;
            _owner.NotifyCancelChanged();
        }
    }

    private async Task<DockerCompactResult?> RetryWithFallbackAsync(CompactRun run, DockerCompactResult result)
    {
        if (!await ConfirmWslShutdownFallbackAsync(result))
        {
            run.Settle(LocalizationSource.Instance.Get(
                result.DockerStopped ? "Docker.Compact.CancelledStopped" : "Docker.Compact.Cancelled"));

            return null;
        }

        var fallbackResult = await _docker.CompactAsync(
            _cts!.Token,
            true,
            stageChanged: run.StageChanged);

        var attempts = new List<DockerCompactStep>(result.Steps)
        {
            new(
                LocalizationSource.Instance.Get("Docker.Compact.FallbackStep"),
                true,
                LocalizationSource.Instance.Get("Docker.Compact.FallbackNote")),
        };

        attempts.AddRange(fallbackResult.Steps);

        return fallbackResult with
        {
            Steps = attempts,
        };
    }

    private void Finish(CompactRun run, DockerCompactResult result)
    {
        if (result.Status == DockerCompactStatus.Canceled)
        {
            _logger.DockerCompactCancelled();

            run.Settle(LocalizationSource.Instance.Get(
                result.DockerStopped ? "Docker.Compact.CancelledStopped" : "Docker.Compact.Cancelled"));

            return;
        }

        if (!result.Succeeded)
        {
            _logger.DockerCompactFailed(new InvalidOperationException(result.Summary));
            _uiDispatcher.Invoke(() => _dialogs.Error(LocalizationSource.Instance.Get("Docker.Compact.DialogTitle"), result.ToDisplayText()));

            run.Settle(LocalizationSource.Instance.Get(
                result.DockerStopped ? "Docker.Compact.FailedStopped" : "Docker.Compact.Failed"));

            return;
        }

        _logger.DockerCompactFinished(result.Summary);
        run.Settle(LocalizationSource.Instance.Get("Docker.Compact.DoneStatus"));

        _uiDispatcher.Invoke(() =>
        {
            _dialogs.Info(LocalizationSource.Instance.Get("Docker.Compact.DialogTitle"), result.ToDisplayText());
            _owner.ForgetSnapshot();
        });
    }

    private async Task<bool> ConfirmWslShutdownFallbackAsync(DockerCompactResult result)
    {
        var distributions = result.WslDistributions.Count > 0
            ? string.Join(", ", result.WslDistributions)
            : LocalizationSource.Instance.Get("Docker.Compact.DistributionsDefault");

        var confirm = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("Docker.Compact.WslTitle"),
            PackIconLucideKind.TriangleAlert,
            [
                LocalizationSource.Instance.Get("Docker.Compact.WslLine1"),
                LocalizationSource.Instance.Get("Docker.Compact.WslLine2"),
                LocalizationSource.Instance.Format("Docker.Compact.WslLine3", distributions),
            ],
            [
                new(LocalizationSource.Instance.Get("Cleanup.Confirm.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Docker.Compact.WslAction"), ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = LocalizationSource.Instance.Get("Docker.Compact.WslWarning"),
        };

        return await _dialogs.ShowAsync(confirm);
    }

    private sealed class CompactRun(DockerCompactViewModel view)
    {
        private int _settled;

        public bool DockerStopped { get; set; }

        public void Settle(string text)
        {
            Volatile.Write(ref _settled, 1);
            view._owner.StatusText = text;
        }

        public void StageChanged(DockerCompactStage stage)
        {
            if (stage != DockerCompactStage.Compacting)
            {
                return;
            }

            DockerStopped = true;
            view._cancellationAllowed = false;

            view._uiDispatcher.Invoke(Announce);
        }

        private void Announce()
        {
            if (Volatile.Read(ref _settled) != 0)
            {
                return;
            }

            view._owner.StatusText = LocalizationSource.Instance.Get("Docker.Compact.DiskpartActive");
            view._owner.NotifyCancelChanged();
        }
    }
}
