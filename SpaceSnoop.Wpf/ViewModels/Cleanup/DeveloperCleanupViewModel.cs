using KeepShell.Services;
using MahApps.Metro.IconPacks;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

public sealed partial class DeveloperCleanupViewModel : ObservableObject, IPageHeader, IPageRefresh, IPageStatus
{
    private readonly NuGetCleanupService _service;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger<DeveloperCleanupViewModel> _logger;
    private readonly CleanupOperation _operation = new();
    private NuGetCleanupPlan? _plan;
    private bool _loaded;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyPropertyChangedFor(nameof(CanClean))]
    [NotifyPropertyChangedFor(nameof(CancelCommand))]
    [NotifyPropertyChangedFor(nameof(StatusCaption))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    [NotifyCanExecuteChangedFor(nameof(CleanCommand))]
    [NotifyCanExecuteChangedFor(nameof(SelectRecommendedCommand))]
    [NotifyCanExecuteChangedFor(nameof(ClearSelectionCommand))]
    private bool _isNuGetBusy;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNuGetActive))]
    [NotifyPropertyChangedFor(nameof(IsProjectsActive))]
    [NotifyPropertyChangedFor(nameof(IsWorkloadsActive))]
    [NotifyPropertyChangedFor(nameof(IsDotNetCleanActive))]
    [NotifyPropertyChangedFor(nameof(RefreshTooltip))]
    [NotifyPropertyChangedFor(nameof(StatusCaption))]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private int _selectedAreaIndex;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusCaption))]
    private string? _statusText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResult))]
    private string? _resultText;

    public ProjectCleanupViewModel Projects { get; }
    public WorkloadCleanupViewModel Workloads { get; }
    public DotNetCleanViewModel DotNetClean { get; }

    [ObservableProperty]
    private IReadOnlyList<SegmentOption> _areas = BuildAreas();

    public bool IsNuGetActive => SelectedAreaIndex == 0;
    public bool IsProjectsActive => SelectedAreaIndex == 1;
    public bool IsWorkloadsActive => SelectedAreaIndex == 2;
    public bool IsDotNetCleanActive => SelectedAreaIndex == 3;
    public bool IsBusy => IsNuGetBusy || Projects.IsBusy || Workloads.IsBusy || DotNetClean.IsBusy;
    public ObservableCollection<NuGetCacheViewModel> Caches { get; } = [];
    public string PageTitle => LocalizationSource.Instance.Get("Cleanup.Dev.PageTitle");
    public string PageDescription => LocalizationSource.Instance.Get("Cleanup.Dev.PageDescription");

    public string? RefreshTooltip => LocalizationSource.Instance.Get(
        IsProjectsActive ? "Cleanup.Dev.TipProjects"
        : IsWorkloadsActive ? "Cleanup.Dev.TipWorkloads"
        : IsDotNetCleanActive ? "Cleanup.Dev.TipDotNetClean"
        : "Cleanup.Dev.TipNuGet");

    public string? StatusCaption => IsNuGetBusy ? LocalizationSource.Instance.Format("Cleanup.Dev.StatusNuGet", StatusText)
        : Projects.IsBusy ? LocalizationSource.Instance.Format("Cleanup.Dev.StatusProjects", Projects.StatusText)
        : Workloads.IsBusy ? LocalizationSource.Instance.Format("Cleanup.Dev.StatusWorkloads", Workloads.StatusText)
        : DotNetClean.IsBusy ? LocalizationSource.Instance.Format("Cleanup.Dev.StatusDotNetClean", DotNetClean.StatusText)
        : IsProjectsActive ? Projects.StatusText
        : IsWorkloadsActive ? Workloads.StatusText
        : IsDotNetCleanActive ? DotNetClean.StatusText : StatusText;

    public bool IsIdle => !IsBusy;
    public bool IsIndeterminate => true;
    public double ProgressValue => 0;
    public double ProgressMax => 1;

    public ICommand? CancelCommand => Projects.IsBusy ? Projects.CancelCommand
        : Workloads.IsBusy ? Workloads.CancelCommand
        : DotNetClean.IsBusy ? DotNetClean.CancelCommand
        : _operation.CanCancel ? CancelOperationCommand : null;

    public bool HasResult => !string.IsNullOrEmpty(ResultText);
    public bool HasCaches => Caches.Count > 0;
    public string TotalText => SizeFormatter.Format(Caches.Sum(x => x.Bytes));
    public string SelectedText => SizeFormatter.Format(Caches.Where(x => x.IsSelected && x.CanSelect).Sum(x => x.Bytes));
    public string SelectionText => LocalizationSource.Instance.Format("Cleanup.Dev.NuGetSelection", Caches.Count(x => x.IsSelected && x.CanSelect), Caches.Count);
    public bool HasSelectedBytes => Caches.Any(x => x.IsSelected && x.CanSelect && x.Bytes > 0);
    public bool CanClean => !IsBusy && _plan is not null && Caches.Any(x => x.IsSelected && x.CanSelect);
    ICommand IPageRefresh.RefreshCommand => RefreshCommand;

    public DeveloperCleanupViewModel(
        NuGetCleanupService service,
        IDialogService dialogs,
        IUiDispatcher uiDispatcher,
        ILogger<DeveloperCleanupViewModel> logger,
        ProjectCleanupViewModel projects,
        WorkloadCleanupViewModel workloads,
        DotNetCleanViewModel dotNetClean)
    {
        _service = service;
        _dialogs = dialogs;
        _uiDispatcher = uiDispatcher;
        _logger = logger;
        Projects = projects;
        Workloads = workloads;
        DotNetClean = dotNetClean;
        Projects.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(StatusCaption));
            OnPropertyChanged(nameof(CanClean));
            OnPropertyChanged(nameof(CancelCommand));
            RefreshCommand.NotifyCanExecuteChanged();
            CleanCommand.NotifyCanExecuteChanged();
            SelectRecommendedCommand.NotifyCanExecuteChanged();
            ClearSelectionCommand.NotifyCanExecuteChanged();
            workloads.IsHostBusy = IsNuGetBusy || Projects.IsBusy || DotNetClean.IsBusy;
            DotNetClean.IsHostBusy = IsNuGetBusy || Projects.IsBusy || Workloads.IsBusy;
        };

        Workloads.PropertyChanged += (_, _) =>
        {
            Projects.IsHostBusy = IsNuGetBusy || Workloads.IsBusy || DotNetClean.IsBusy;
            DotNetClean.IsHostBusy = IsNuGetBusy || Projects.IsBusy || Workloads.IsBusy;
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(CanClean));
            OnPropertyChanged(nameof(CancelCommand));
            OnPropertyChanged(nameof(StatusCaption));
            RefreshCommand.NotifyCanExecuteChanged();
            CleanCommand.NotifyCanExecuteChanged();
            SelectRecommendedCommand.NotifyCanExecuteChanged();
            ClearSelectionCommand.NotifyCanExecuteChanged();
        };

        DotNetClean.PropertyChanged += (_, _) =>
        {
            Projects.IsHostBusy = IsNuGetBusy || Workloads.IsBusy || DotNetClean.IsBusy;
            Workloads.IsHostBusy = IsNuGetBusy || Projects.IsBusy || DotNetClean.IsBusy;
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsIdle));
            OnPropertyChanged(nameof(CanClean));
            OnPropertyChanged(nameof(CancelCommand));
            OnPropertyChanged(nameof(StatusCaption));
            RefreshCommand.NotifyCanExecuteChanged();
            CleanCommand.NotifyCanExecuteChanged();
            SelectRecommendedCommand.NotifyCanExecuteChanged();
            ClearSelectionCommand.NotifyCanExecuteChanged();
        };

        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
    }

    private void OnLanguageChanged()
    {
        var areaIndex = SelectedAreaIndex;
        Areas = BuildAreas();
        if (areaIndex >= 0 && areaIndex < Areas.Count)
        {
            SelectedAreaIndex = areaIndex;
        }

        OnPropertyChanged(nameof(SelectedAreaIndex));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        OnPropertyChanged(nameof(RefreshTooltip));
        OnPropertyChanged(nameof(StatusCaption));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(SelectedText));
        OnPropertyChanged(nameof(SelectionText));

        foreach (var cache in Caches)
        {
            cache.RefreshLanguage();
        }
    }

    private static IReadOnlyList<SegmentOption> BuildAreas()
    {
        return
        [
            new(PackIconLucideKind.Package, LocalizationSource.Instance.Get("Cleanup.Dev.Area.NuGet"), LocalizationSource.Instance.Get("Cleanup.Dev.Area.NuGetTip")),
            new(PackIconLucideKind.Folder, LocalizationSource.Instance.Get("Cleanup.Dev.Area.Projects"), LocalizationSource.Instance.Get("Cleanup.Dev.Area.ProjectsTip")),
            new(PackIconLucideKind.HardDrive, LocalizationSource.Instance.Get("Cleanup.Dev.Area.Workloads"), LocalizationSource.Instance.Get("Cleanup.Dev.Area.WorkloadsTip")),
            new(PackIconLucideKind.Terminal, LocalizationSource.Instance.Get("Cleanup.Dev.Area.DotNetClean"), LocalizationSource.Instance.Get("Cleanup.Dev.Area.DotNetCleanTip")),
        ];
    }

    public Task EnsureLoadedAsync()
    {
        if (_loaded || IsBusy || !IsNuGetActive)
        {
            return Task.CompletedTask;
        }

        return ScanNuGetAsync();
    }

    partial void OnSelectedAreaIndexChanged(int value)
    {
        if (value == 0)
        {
            _ = EnsureLoadedAsync();
        }
    }

    partial void OnIsNuGetBusyChanged(bool value)
    {
        Projects.IsHostBusy = value || Workloads.IsBusy || DotNetClean.IsBusy;
        Workloads.IsHostBusy = value || Projects.IsBusy || DotNetClean.IsBusy;
        DotNetClean.IsHostBusy = value || Projects.IsBusy || Workloads.IsBusy;
    }

    private bool CanRefresh()
    {
        return IsIdle
            && (!IsProjectsActive || Projects.FindCommand.CanExecute(null))
            && (!IsDotNetCleanActive || DotNetClean.InspectCommand.CanExecute(null));
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (IsProjectsActive)
        {
            await Projects.FindCommand.ExecuteAsync(null);
            return;
        }

        if (IsWorkloadsActive)
        {
            await Workloads.InspectCommand.ExecuteAsync(null);
            return;
        }

        if (IsDotNetCleanActive)
        {
            await DotNetClean.InspectCommand.ExecuteAsync(null);
            return;
        }

        await ScanNuGetAsync();
    }

    private async Task ScanNuGetAsync()
    {
        _operation.Begin(value => IsNuGetBusy = value);
        ResultText = null;
        try
        {
            await ScanAsync(_operation.Token);
        }
        catch (OperationCanceledException)
        {
            StatusText = LocalizationSource.Instance.Get("Cleanup.Dev.NuGetMeasureCancelled");
        }
        catch (Exception exception)
        {
            _logger.DeveloperCleanupFailed(exception.Unwrap());
            StatusText = exception.Unwrap().Message;
        }
        finally
        {
            _operation.End();
        }
    }

    private async Task ScanAsync(CancellationToken token)
    {
        _plan = null;
        ClearRows();
        StatusText = LocalizationSource.Instance.Get("Cleanup.Dev.NuGetMeasuring");
        var plan = await _service.ScanAsync(token);
        _uiDispatcher.Invoke(() =>
        {
            _loaded = true;
            _plan = plan;
            foreach (var scan in plan.Caches)
            {
                var row = new NuGetCacheViewModel(scan);
                row.PropertyChanged += OnSelectionChanged;
                Caches.Add(row);
            }

            var excludedPackages = plan.Caches.Sum(x => x.ExcludedPackages);
            StatusText = LocalizationSource.Instance.Get(
                plan.Caches.Any(x => x.Errors.Count > 0) ? "Cleanup.Dev.NuGetDoneWithErrors" : "Cleanup.Dev.NuGetDone");
            if (excludedPackages > 0)
            {
                StatusText += LocalizationSource.Instance.Format("Cleanup.Dev.NuGetExcludedPackages", excludedPackages);
            }

            NotifySelection();
        });
    }

    [RelayCommand(CanExecute = nameof(CanClean))]
    private async Task CleanAsync()
    {
        if (!CanClean || _plan is null)
        {
            return;
        }

        var plan = _plan;
        var selected = Caches.Where(x => x.IsSelected && x.CanSelect).ToArray();
        var selectedKinds = selected.Select(x => x.Kind).ToArray();
        var lines = new List<ConfirmLine>
        {
            new ConfirmTextLine(LocalizationSource.Instance.Get("Cleanup.Dev.NuGetStopLine")),
            new ConfirmTextLine(LocalizationSource.Instance.Get("Cleanup.Dev.NuGetSnapshotLine")),
        };

        foreach (var row in selected)
        {
            lines.Add(new ConfirmMetricLine(row.Name, row.FilesText, row.SizeText));
            lines.Add(new ConfirmTextLine(row.Path));
            if (row.Kind == NuGetCacheKind.GlobalPackages)
            {
                lines.Add(new ConfirmTextLine(row.Description, ConfirmTextTone.Strong));
            }
        }

        var confirmation = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("Cleanup.Dev.NuGetDialogTitle"),
            PackIconLucideKind.Trash2,
            lines,
            [
                new(LocalizationSource.Instance.Get("Cleanup.Confirm.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Cleanup.Dev.NuGetConfirmAction"), ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = LocalizationSource.Instance.Get("Cleanup.Dev.NuGetWarning"),
        };

        _operation.Begin(value => IsNuGetBusy = value);
        try
        {
            var confirmationTask = _operation.ConfirmAsync(_dialogs, confirmation);
            OnPropertyChanged(nameof(CancelCommand));
            var confirmed = await confirmationTask;
            OnPropertyChanged(nameof(CancelCommand));
            if (!confirmed)
            {
                return;
            }

            if (!ReferenceEquals(_plan, plan)
                || !selectedKinds.SequenceEqual(Caches.Where(x => x.IsSelected && x.CanSelect).Select(x => x.Kind)))
            {
                StatusText = LocalizationSource.Instance.Get("Cleanup.Dev.NuGetPlanChanged");
                return;
            }

            _plan = null;
            StatusText = LocalizationSource.Instance.Get("Cleanup.Dev.NuGetCleaning");
            var result = await _service.CleanAsync(plan, selected.Select(x => x.Kind).ToArray(), null, _operation.Token);
            ResultText =
                LocalizationSource.Instance.Format(
                    "Cleanup.Dev.NuGetResult",
                    CleanupOutcomeText.For(result),
                    result.Deleted.ToString("N0"),
                    SizeFormatter.Format(result.FreedBytes),
                    result.Skipped.ToString("N0"))
                + (result.Errors.Count == 0 ? string.Empty : Environment.NewLine + string.Join(Environment.NewLine, result.Errors));

            _logger.DeveloperCleanupFinished(result.Deleted, result.FreedBytes, result.Skipped, result.Cancelled);
            _operation.RestartCancellation();
            try
            {
                await ScanAsync(_operation.Token);
            }
            catch (OperationCanceledException)
            {
                StatusText = LocalizationSource.Instance.Get("Cleanup.Dev.NuGetRemeasureCancelled");
            }
            catch (Exception exception)
            {
                _logger.DeveloperCleanupFailed(exception.Unwrap());
                StatusText = LocalizationSource.Instance.Format("Cleanup.Dev.NuGetRemeasureFailed", exception.Unwrap().Message);
            }
        }
        catch (Exception exception)
        {
            _plan = null;
            _logger.DeveloperCleanupFailed(exception.Unwrap());
            StatusText = exception.Unwrap().Message;
        }
        finally
        {
            _operation.End();
        }
    }

    [RelayCommand]
    private void CancelOperation()
    {
        _operation.Cancel();
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void SelectRecommended()
    {
        if (IsBusy)
        {
            return;
        }

        foreach (var row in Caches)
        {
            row.IsSelected = row.CanSelect && row.IsRecommended;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ClearSelection()
    {
        if (IsBusy)
        {
            return;
        }

        foreach (var row in Caches)
        {
            row.IsSelected = false;
        }
    }

    private void ClearRows()
    {
        _uiDispatcher.Invoke(() =>
        {
            foreach (var row in Caches)
            {
                row.PropertyChanged -= OnSelectionChanged;
            }

            Caches.Clear();
            NotifySelection();
        });
    }

    private void OnSelectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(NuGetCacheViewModel.IsSelected))
        {
            NotifySelection();
        }
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(HasCaches));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(SelectedText));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(HasSelectedBytes));
        OnPropertyChanged(nameof(CanClean));
        CleanCommand.NotifyCanExecuteChanged();
    }
}
