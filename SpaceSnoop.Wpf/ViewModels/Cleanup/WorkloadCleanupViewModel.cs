using KeepShell.Services;
using MahApps.Metro.IconPacks;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

public sealed partial class WorkloadCleanupViewModel : ObservableObject
{
    private readonly WorkloadCleanupService _service;
    private readonly IDialogService _dialogs;
    private readonly IShellLauncher _shell;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<WorkloadCleanupViewModel> _logger;
    private readonly CleanupOperation _operation = new();
    private WorkloadCleanupPlan? _plan;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyPropertyChangedFor(nameof(CancelCommand))]
    [NotifyCanExecuteChangedFor(nameof(InspectCommand))]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(InspectCommand))]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    private bool _isHostBusy;

    [ObservableProperty]
    private string? _statusText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string? _resultText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlan))]
    private WorkloadContext? _displayPlan;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenLogCommand))]
    private string? _logPath;

    public bool IsIdle => !IsBusy && !IsHostBusy;
    public bool HasPlan => DisplayPlan is not null;
    public bool HasResult => !string.IsNullOrEmpty(ResultText);
    public ICommand? CancelCommand => IsBusy ? CancelOperationCommand : null;

    private bool CanClean => IsIdle && _plan is not null;

    public WorkloadCleanupViewModel(
        WorkloadCleanupService service,
        IDialogService dialogs,
        IShellLauncher shell,
        IUiDispatcher dispatcher,
        ILogger<WorkloadCleanupViewModel> logger)
    {
        _service = service;
        _dialogs = dialogs;
        _shell = shell;
        _dispatcher = dispatcher;
        _logger = logger;
    }

    private bool CanInspect()
    {
        return IsIdle;
    }

    [RelayCommand(CanExecute = nameof(CanInspect))]
    private async Task InspectAsync()
    {
        if (!CanInspect())
        {
            return;
        }

        _operation.Begin(value => IsBusy = value);
        _plan = null;
        DisplayPlan = null;
        LogPath = null;
        ResultText = null;
        StatusText = Strings.Cleanup_Workload_Checking;
        try
        {
            var plan = await _service.InspectAsync(_operation.Token);
            _dispatcher.Invoke(() =>
            {
                _plan = plan;
                DisplayPlan = new(
                    plan.Executable,
                    plan.WorkingDirectory,
                    plan.SdkVersion,
                    plan.InstalledWorkloads,
                    plan.Command);

                LogPath = plan.WorkloadListLogPath;
                StatusText = Strings.Cleanup_DotNet_CheckDone;
            });
        }
        catch (OperationCanceledException)
        {
            StatusText = Strings.Cleanup_DotNet_CheckCancelled;
        }
        catch (WorkloadInspectionException exception) when (exception.Outcome == DotNetCliOutcome.Cancelled)
        {
            LogPath = exception.LogPath;
            ResultText = exception.OutputTail.Length == 0 ? null : exception.OutputTail;
            StatusText = Strings.Cleanup_DotNet_CheckCancelled;
        }
        catch (Exception exception)
        {
            _logger.WorkloadCleanupFailed(exception);
            if (exception is WorkloadInspectionException inspection)
            {
                LogPath = inspection.LogPath;
                ResultText = exception.Message + Environment.NewLine + inspection.OutputTail;
            }

            StatusText = exception.Message;
        }
        finally
        {
            _operation.End();
        }
    }

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        if (!CanClean || _plan is null)
        {
            return;
        }

        var plan = _plan;
        var confirmation = new ConfirmDialogViewModel(
            Strings.Cleanup_Workload_DialogTitle,
            PackIconLucideKind.Trash2,
            [
                new ConfirmTextLine(Strings.Format_Cleanup_DotNet_CommandLine(plan.Command), ConfirmTextTone.Strong),
                new ConfirmTextLine(Strings.Format_Cleanup_DotNet_ExeLine(plan.Executable)),
                new ConfirmTextLine(Strings.Format_Cleanup_DotNet_WorkDirLine(plan.WorkingDirectory)),
                new ConfirmTextLine(Strings.Format_Cleanup_DotNet_SdkLine(plan.SdkVersion)),
                new ConfirmTextLine(Strings.Format_Cleanup_Workload_InstalledLine(Environment.NewLine, plan.InstalledWorkloads)),
                new ConfirmTextLine(
                    Strings.Cleanup_Workload_IrreversibleLine,
                    ConfirmTextTone.Strong),
                new ConfirmTextLine(Strings.Cleanup_Workload_ScopeNote),
            ],
            [new(Strings.Cleanup_Confirm_Cancel, ConfirmChoiceKind.Dismissive), new(Strings.Cleanup_Confirm_Clean, ConfirmChoiceKind.Destructive)])
        {
            Warning = Strings.Cleanup_Workload_Warning,
        };

        _operation.Begin(value => IsBusy = value);
        try
        {
            if (!await _operation.ConfirmAsync(_dialogs, confirmation))
            {
                return;
            }

            if (!ReferenceEquals(_plan, plan) || DateTime.UtcNow > plan.ExpiresUtc)
            {
                _plan = null;
                DisplayPlan = null;
                StatusText = Strings.Cleanup_DotNet_PlanStale;
                return;
            }

            _plan = null;
            StatusText = Strings.Cleanup_Workload_Running;
            var report = await _service.CleanAsync(plan, _operation.Token);
            var outcome = CleanupOutcomeText.For(report.Outcome);

            ResultText = outcome
                + (report.ExitCode is { } code ? Strings.Format_Cleanup_DotNet_ExitCodeSuffix(code) : ".")
                + (report.Error is null ? string.Empty : Environment.NewLine + report.Error)
                + (report.OutputTail.Length == 0 ? string.Empty : Environment.NewLine + report.OutputTail)
                + (report.OutputTruncated ? Environment.NewLine + Strings.Cleanup_DotNet_TruncatedOutput : string.Empty)
                + (report.Cancelled || !report.Succeeded ? Environment.NewLine + Strings.Cleanup_Workload_PartialResult : string.Empty);

            StatusText = outcome + ".";
            if (!string.IsNullOrEmpty(report.LogPath))
            {
                LogPath = report.LogPath;
            }

            _logger.WorkloadCleanupFinished(report.Outcome.ToString(), report.ExitCode, report.LogPath);
        }
        catch (Exception exception)
        {
            _logger.WorkloadCleanupFailed(exception);
            StatusText = exception.Message;
            ResultText = exception.Message;
        }
        finally
        {
            _operation.End();
        }
    }

    private bool CanOpenLog()
    {
        return !string.IsNullOrWhiteSpace(LogPath);
    }

    [RelayCommand(CanExecute = nameof(CanOpenLog))]
    private void OpenLog()
    {
        if (CanOpenLog())
        {
            _shell.Reveal(LogPath!);
        }
    }

    [RelayCommand]
    private void CancelOperation()
    {
        _operation.Cancel();
    }
}

public sealed record WorkloadContext(
    string Executable,
    string WorkingDirectory,
    string SdkVersion,
    string InstalledWorkloads,
    string Command);
