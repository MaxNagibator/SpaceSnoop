using KeepShell.Services;
using KeepShell.Updates;
using KeepShell.Updates.Wpf;
using MahApps.Metro.IconPacks;
using System.ComponentModel;

namespace SpaceSnoop.Wpf.ViewModels;

public sealed partial class UpdateBannerViewModel : UpdateBannerViewModelBase
{
    private readonly IUpdateEnvironment _environment;
    private readonly IDialogService _dialogs;
    private readonly IShellLauncher _launcher;
    private readonly IApplicationLifetime _lifetime;
    private readonly ILogger<UpdateBannerViewModel> _logger;

    private bool _skipNextConfirm;

    public UpdateBannerViewModel(
        IUpdateCoordinator coordinator,
        IUpdateEnvironment environment,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        IShellLauncher launcher,
        IApplicationLifetime lifetime,
        ILogger<UpdateBannerViewModel> logger)
        : base(coordinator, dispatcher, launcher)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(lifetime);
        ArgumentNullException.ThrowIfNull(logger);

        _environment = environment;
        _dialogs = dialogs;
        _launcher = launcher;
        _lifetime = lifetime;
        _logger = logger;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
    }

    public bool IsPillVisible => Stage is UpdateStage.Available or UpdateStage.Downloading or UpdateStage.ReadyToApply;

    public string PillText => Stage switch
    {
        UpdateStage.Downloading => LocalizationSource.Instance.Format("UpdateBanner.Downloading", Progress),
        UpdateStage.ReadyToApply => LocalizationSource.Instance.Get("UpdateBanner.ReadyToApply"),
        UpdateStage.Available when Coordinator.Candidate is { } candidate => LocalizationSource.Instance.Format("UpdateBanner.Available", candidate.Version),
        _ => string.Empty,
    };

    public string PillTooltip => Stage switch
    {
        UpdateStage.Downloading => LocalizationSource.Instance.Get("UpdateBanner.Tooltip.Downloading"),
        UpdateStage.ReadyToApply => LocalizationSource.Instance.Get("UpdateBanner.Tooltip.ReadyToApply"),
        _ => LocalizationSource.Instance.Get("UpdateBanner.Tooltip.Default"),
    };

    protected override bool SupportsApplyNow => true;

    public async Task CancelInstallAsync(CancellationToken cancellationToken = default)
    {
        CancelDownload();
        await Coordinator.CancelPendingDownloadsAsync(cancellationToken).ConfigureAwait(false);

        if (DownloadCommand.ExecutionTask is { } downloadTask)
        {
            await downloadTask.WaitAsync(cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (e.PropertyName is nameof(Stage) or nameof(Progress) or nameof(IsVisible))
        {
            OnPropertyChanged(nameof(IsPillVisible));
            OnPropertyChanged(nameof(PillText));
            OnPropertyChanged(nameof(PillTooltip));
        }
    }

    protected override async Task ShowNotesAsync(UpdateCandidate candidate, CancellationToken cancellationToken)
    {
        var isReady = Stage == UpdateStage.ReadyToApply && Coordinator.Pending is not null;
        var dialog = UpdateDetailsDialogViewModel.ForCandidate(
            candidate,
            _environment.CurrentVersion,
            UpdateDeliveryMode.SingleFileSwap,
            isReady);

        if (!await _dialogs.ShowAsync(dialog).ConfigureAwait(true))
        {
            return;
        }

        if (dialog.ChosenAction == UpdateDetailsAction.OpenReleasePage)
        {
            _launcher.Open(candidate.NotesUrl);
            return;
        }

        if (dialog.ChosenAction != UpdateDetailsAction.Install)
        {
            return;
        }

        _skipNextConfirm = true;

        try
        {
            if (isReady)
            {
                await ApplyCommand.ExecuteAsync(null).ConfigureAwait(true);
            }
            else
            {
                await DownloadCommand.ExecuteAsync(null).ConfigureAwait(true);

                if (Coordinator.Stage == UpdateStage.Failed)
                {
                    _dialogs.Error(
                        LocalizationSource.Instance.Get("UpdateBanner.ErrorTitle"),
                        Coordinator.Error ?? LocalizationSource.Instance.Get("UpdateBanner.DownloadFailed"));
                }
            }
        }
        finally
        {
            _skipNextConfirm = false;
        }
    }

    protected override async Task<bool> ConfirmDownloadAsync(UpdateCandidate candidate, CancellationToken cancellationToken)
    {
        if (_skipNextConfirm)
        {
            return true;
        }

        var dialog = UpdateDetailsDialogViewModel.ForCandidate(
            candidate,
            _environment.CurrentVersion,
            UpdateDeliveryMode.SingleFileSwap);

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

    protected override async Task<bool> ConfirmApplyAsync(PendingUpdate pending, CancellationToken cancellationToken)
    {
        if (_skipNextConfirm)
        {
            return true;
        }

        var confirm = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("UpdateBanner.ConfirmTitle"),
            PackIconLucideKind.Download,
            [
                new ConfirmTextLine(LocalizationSource.Instance.Format("UpdateBanner.ConfirmReadyLine", pending.Version)),
                new ConfirmTextLine(LocalizationSource.Instance.Get("UpdateBanner.ConfirmRestartLine")),
            ],
            [
                new(LocalizationSource.Instance.Get("UpdateBanner.ConfirmNotNow"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("UpdateBanner.ConfirmInstallNow"), ConfirmChoiceKind.Primary),
            ]);

        return await _dialogs.ShowAsync(confirm).ConfigureAwait(true);
    }

    protected override void OnDownloadReady(PendingUpdate pending)
    {
        _logger.UpdateDownloaded(pending.StagedPath);
        _lifetime.Shutdown();
    }

    [RelayCommand]
    private async Task PrimaryActionAsync()
    {
        if (Stage == UpdateStage.Downloading)
        {
            return;
        }

        if (Stage == UpdateStage.ReadyToApply)
        {
            if (Coordinator.Candidate is not null)
            {
                await OpenNotesCommand.ExecuteAsync(null).ConfigureAwait(true);
                return;
            }

            if (Coordinator.Pending is not null)
            {
                await ApplyCommand.ExecuteAsync(null).ConfigureAwait(true);
            }

            return;
        }

        if (Coordinator.Candidate is not null)
        {
            await OpenNotesCommand.ExecuteAsync(null).ConfigureAwait(true);
        }
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(PillText));
        OnPropertyChanged(nameof(PillTooltip));
    }
}
