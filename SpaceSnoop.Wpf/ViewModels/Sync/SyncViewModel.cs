using KeepShell.Services;
using System.ComponentModel;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

public sealed partial class SyncViewModel : ObservableObject, IPageHeader, IPageStatus
{
    private readonly ISettingsStore _settings;
    private readonly IAppNavigator _navigator;

    [ObservableProperty]
    private string _summaryText = LocalizationSource.Instance.Get("Sync.NotCompared");

    public event Action<SyncProfileRun>? ProfileRunCompleted;

    public SyncGitViewModel Git { get; }

    public SyncSessionViewModel Session { get; }

    public SyncSetupViewModel Setup { get; }

    public SyncOperationsViewModel Operations { get; }

    public SyncExportViewModel Export { get; }

    public SyncRowsViewModel Rows { get; }

    public SyncLedgerViewModel Ledger { get; }

    public string PageTitle => LocalizationSource.Instance.Get("Sync.PageTitle");

    public string PageDescription => LocalizationSource.Instance.Get("Sync.PageDescription");

    public bool IsBusy => Session.IsBusy;

    public string? StatusCaption => Session.StatusCaption;

    public bool IsIndeterminate => Session.IsIndeterminate;

    public double ProgressValue => Session.ProgressValue;

    public double ProgressMax => Session.ProgressMax;

    public ICommand CancelCommand => Session.CancelCommand;

    public SyncViewModel(
        ISettingsStore settings,
        IDialogService dialogs,
        OperationPreferences operations,
        AgentPreferences agent,
        ILogger<SyncViewModel> logger,
        CompareDirectoriesUseCase compare,
        ExecuteSyncUseCase sync,
        ToastNotifier notifier,
        PerformanceOperations performance,
        IFilePicker filePicker,
        IUiDispatcher uiDispatcher,
        IAppNavigator navigator,
        Action<SyncProfileRun>? onProfileRunCompleted = null)
    {
        _settings = settings;
        _navigator = navigator;
        ProfileRunCompleted += onProfileRunCompleted;

        Session = new(dialogs, logger, notifier, performance, uiDispatcher, summary => SummaryText = summary);
        Session.PropertyChanged += OnSessionPropertyChanged;

        Git = new(settings, dialogs, logger);

        Setup = new(settings, dialogs, operations, filePicker, () => !IsBusy, message => Session.StatusCaption = message, uiDispatcher);
        Setup.ProfileSelected += ApplyProfile;

        Ledger = new(Git, () => new(Setup.DirectionIconKind, Setup.DirectionText(), Setup.CurrentMode == SyncMode.Bidirectional));
        Ledger.PropertyChanged += OnLedgerPropertyChanged;

        Operations = new(
            settings,
            dialogs,
            logger,
            compare,
            sync,
            notifier,
            Setup,
            Session,
            Git,
            Ledger,
            summary => SummaryText = summary);

        Operations.ComparisonChanged += OnComparisonChanged;
        Operations.ProfileRunCompleted += RaiseProfileRun;

        Setup.InputChanged += Operations.DiscardComparisonIfInputChanged;
        Setup.ModeChanged += Operations.ReapplyMode;

        Export = new(
            dialogs,
            logger,
            notifier,
            filePicker,
            Setup,
            Session,
            Git,
            () => Operations.Result,
            () => Operations.LastReport);

        Rows = new(settings, operations, agent, Operations.CompareContentAsync, AskAgentAbout);
        Rows.ActionsChanged += UpdateSummary;

        _settings.Changed += OnSettingsChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        Setup.RefreshLanguage();
        Git.RefreshLanguage();
        Ledger.RefreshLanguage();
        Operations.NotifyPlanChanged();
        UpdateSummaryText();

        if (Operations.Result is not null)
        {
            Rows.Rebuild();
        }
    }

    public void ApplyProfile(SyncProfile profile)
    {
        ApplyProfile(profile, null);
    }

    public void ApplyProfile(SyncProfile profile, ComparisonResult? comparison)
    {
        Operations.ClearComparison();
        Setup.Apply(profile);

        if (comparison is null)
        {
            Session.StatusCaption = LocalizationSource.Instance.Format("Sync.ProfileApplied", profile.Name);
            return;
        }

        Operations.AdoptComparison(comparison);
        Session.StatusCaption = LocalizationSource.Instance.Format("Sync.ProfileAppliedWithComparison", profile.Name);
    }

    private void OnSettingsChanged(object? sender, string key)
    {
        if (key == SettingsKeys.ScheduleProfiles)
        {
            Setup.Profiles.Load();
        }
        else if (key == SettingsKeys.SyncGroupFolders && Operations.Result is not null && Rows.FlatView)
        {
            Rows.Rebuild();
        }
    }

    private void AskAgentAbout(SyncNodeViewModel node)
    {
        _navigator.AskAgent(
            ChatQuestion.ForSyncNode(
                node.RelativePath,
                node.Status,
                node.IsDirectory,
                node.LeftSizeText,
                node.RightSizeText,
                node.DiffReason));
    }

    private void RaiseProfileRun(SyncProfileRun run)
    {
        ProfileRunCompleted?.Invoke(run);
    }

    private void OnComparisonChanged(SyncComparisonChange change)
    {
        switch (change)
        {
            case SyncComparisonChange.Reloaded:
                Rows.Update(Operations.Result, Operations.Outcomes, Operations.DirSizeCache, true);
                UpdateSummary();
                break;

            case SyncComparisonChange.Recomputed:
                Rows.Update(Operations.Result, Operations.Outcomes, Operations.DirSizeCache);
                UpdateSummary();
                break;

            case SyncComparisonChange.Rebuilt:
                Rows.Rebuild();
                UpdateSummary();
                break;

            case SyncComparisonChange.Applied:
                Rows.Update(Operations.Result, Operations.Outcomes, Operations.DirSizeCache);
                Ledger.RefreshAfterSync(Operations.Outcomes);
                Operations.RefreshPending();
                UpdateSummaryText();
                break;
        }
    }

    private void OnSessionPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(IsBusy):
                OnPropertyChanged(nameof(IsBusy));
                Setup.NotifyBusyChanged();
                Operations.NotifyBusyChanged();
                Export.ExportComparisonCommand.NotifyCanExecuteChanged();
                break;

            case nameof(StatusCaption):
            case nameof(IsIndeterminate):
            case nameof(ProgressValue):
            case nameof(ProgressMax):
                OnPropertyChanged(e.PropertyName);
                break;
        }
    }

    private void OnLedgerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SyncLedgerViewModel.SyncIsPrimary))
        {
            Operations.NotifyPlanChanged();
            Export.ExportComparisonCommand.NotifyCanExecuteChanged();
        }
    }

    private void UpdateSummary()
    {
        Operations.RefreshPending();
        Ledger.Update(Operations.Result, Operations.HashesCompared);

        UpdateSummaryText();
    }

    private void UpdateSummaryText()
    {
        SummaryText = Operations.Result is null
            ? LocalizationSource.Instance.Get("Sync.NotCompared")
            : LocalizationSource.Instance.Format(
                "Sync.SummaryLine",
                Ledger.IdenticalCount,
                Ledger.LeftOnlyCount,
                Ledger.RightOnlyCount,
                Ledger.ModifiedCount,
                Ledger.ConflictCount);
    }
}
