using KeepShell.Services;
using KeepShell.Updates;
using KeepShell.Updates.Wpf;
using System.ComponentModel;
using System.Globalization;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed partial class UpdateSettingsSectionViewModel : UpdateSettingsSectionViewModelBase
{
    private readonly ISettingsStore _settingsStore;
    private readonly UpdateSettingsKeys _keys;
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _dispatcher;
    private readonly IShellLauncher _launcher;
    private readonly IApplicationLifetime _lifetime;
    private readonly ILogger<UpdateSettingsSectionViewModel> _logger;
    private readonly Lock _installLock = new();

    private CancellationTokenSource? _installCts;
    private Task<bool>? _activeInstallTask;
    private bool _isInstalling;
    private bool _isClosePending;
    private bool _suppressReload;
    private bool _disposed;

    [ObservableProperty]
    private bool _autoInstall;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallUpdateCommand))]
    [NotifyPropertyChangedFor(nameof(CanCheckNow))]
    private bool _isBusy;

    [ObservableProperty]
    private string _currentVersionText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStatus))]
    private string _statusText = string.Empty;

    [ObservableProperty]
    private StatusSeverity _statusSeverity;

    [ObservableProperty]
    private string _repositoryHintText = string.Empty;

    [ObservableProperty]
    private StatusSeverity _repositoryHintSeverity;

    public UpdateSettingsSectionViewModel(
        IUpdateSettings updateSettings,
        IUpdateCoordinator coordinator,
        UpdateOptions options,
        IUpdateEnvironment environment,
        ISettingsStore settingsStore,
        UpdateSettingsKeys keys,
        IDialogService dialogs,
        IUiDispatcher dispatcher,
        IShellLauncher launcher,
        IApplicationLifetime lifetime,
        ILogger<UpdateSettingsSectionViewModel> logger)
        : base(updateSettings, coordinator, options, environment, dispatcher)
    {
        ArgumentNullException.ThrowIfNull(settingsStore);
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(launcher);
        ArgumentNullException.ThrowIfNull(lifetime);
        ArgumentNullException.ThrowIfNull(logger);

        _settingsStore = settingsStore;
        _keys = keys;
        _dialogs = dialogs;
        _dispatcher = dispatcher;
        _launcher = launcher;
        _lifetime = lifetime;
        _logger = logger;

        _autoInstall = ApplyMode == UpdateApplyMode.Automatic;
        CurrentVersionText = Strings.Format_Settings_Update_CurrentVersion(UpdatePresentation.DisplayVersion(Environment.CurrentVersion), Environment.RuntimeMajor);
        _settingsStore.Changed += OnSettingsStoreChanged;

        RefreshRepositoryHint();
        RefreshStatus();
    }

    public bool CanCheckNow => !IsBusy && Coordinator.IsUpdatable;

    public bool HasStatus => !string.IsNullOrWhiteSpace(StatusText);

    public bool HasAction => Coordinator.IsUpdatable && (Candidate is not null || Pending is not null);

    public string ActionText => (IsDownloading, Pending) switch
    {
        (true, _) => Strings.Format_Settings_Update_ActionDownloading(Progress),
        (false, not null) => Strings.Settings_Update_ActionInstallNow,
        _ => Strings.Settings_Update_ActionNotes,
    };

    protected override bool AutoSave => true;

    public void Reload()
    {
        _suppressReload = true;
        try
        {
            ReloadFromSettings();
            AutoInstall = ApplyMode == UpdateApplyMode.Automatic;
            RefreshRepositoryHint();
            RefreshStatus();
            OnPropertyChanged(nameof(CanCheckNow));
            OnPropertyChanged(nameof(HasAction));
            OnPropertyChanged(nameof(ActionText));
            InstallUpdateCommand.NotifyCanExecuteChanged();
        }
        finally
        {
            _suppressReload = false;
        }
    }

    protected override void OnCoordinatorSynced()
    {
        UpdateBusyState();
        RefreshStatus();
        OnPropertyChanged(nameof(HasAction));
        OnPropertyChanged(nameof(ActionText));
        InstallUpdateCommand.NotifyCanExecuteChanged();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        switch (e.PropertyName)
        {
            case nameof(AllowFrameworkDependentUpdate):
            case nameof(IsUpdatable):
                OnPropertyChanged(nameof(CanCheckNow));
                OnPropertyChanged(nameof(HasAction));
                RefreshStatus();
                InstallUpdateCommand.NotifyCanExecuteChanged();
                break;

            case nameof(RepositoryOverride):
                RefreshRepositoryHint();
                break;

            case nameof(IsChecking):
            case nameof(IsDownloading):
                UpdateBusyState();
                OnPropertyChanged(nameof(ActionText));
                break;
        }
    }

    partial void OnAutoInstallChanged(bool value)
    {
        if (_suppressReload)
        {
            return;
        }

        ApplyMode = value ? UpdateApplyMode.Automatic : UpdateApplyMode.Notify;
    }

    [RelayCommand]
    private void SetRepositoryPreset(string? repository)
    {
        var trimmed = repository?.Trim() ?? string.Empty;
        RepositoryOverride = string.Equals(trimmed, DefaultRepository, StringComparison.OrdinalIgnoreCase)
            ? string.Empty
            : trimmed;
    }

    private void OnSettingsStoreChanged(object? sender, string key)
    {
        if (!IsUpdateKey(key))
        {
            return;
        }

        lock (_installLock)
        {
            if (_disposed)
            {
                return;
            }
        }

        _dispatcher.Invoke(Reload);
    }

    private bool IsUpdateKey(string key)
    {
        return string.Equals(key, _keys.AutomaticCheckEnabled, StringComparison.Ordinal)
               || string.Equals(key, _keys.CheckIntervalHours, StringComparison.Ordinal)
               || string.Equals(key, _keys.ApplyMode, StringComparison.Ordinal)
               || string.Equals(key, _keys.AllowFrameworkDependentUpdate, StringComparison.Ordinal)
               || string.Equals(key, _keys.SkippedVersion, StringComparison.Ordinal)
               || string.Equals(key, _keys.RepositoryOverride, StringComparison.Ordinal)
               || string.Equals(key, _keys.LastCheckUtc, StringComparison.Ordinal);
    }

    private void UpdateBusyState()
    {
        IsBusy = _isInstalling || _isClosePending || IsChecking || IsDownloading;
    }

    private void RefreshRepositoryHint()
    {
        var text = RepositoryOverride.Trim();

        if (text.Length == 0)
        {
            RepositoryHintText = Strings.Format_Settings_Update_RepoEmpty(DefaultRepository);
            RepositoryHintSeverity = StatusSeverity.None;
        }
        else if (UpdateRepository.IsValidSlug(text))
        {
            RepositoryHintText = Strings.Format_Settings_Update_RepoSelected(text);
            RepositoryHintSeverity = StatusSeverity.Success;
        }
        else
        {
            RepositoryHintText = Strings.Settings_Update_RepoInvalid;
            RepositoryHintSeverity = StatusSeverity.Error;
        }
    }

    private void RefreshStatus()
    {
        if (Environment.Kind == UpdateKind.None)
        {
            (StatusText, StatusSeverity) = (Strings.Settings_Update_StatusUnsupported, StatusSeverity.None);
            return;
        }

        if (!Coordinator.IsUpdatable)
        {
            var message = AllowFrameworkDependentUpdate
                ? Strings.Settings_Update_StatusReady
                : Strings.Settings_Update_StatusDisabledFramework;

            (StatusText, StatusSeverity) = (message, StatusSeverity.None);
            return;
        }

        if (IsChecking)
        {
            (StatusText, StatusSeverity) = (Strings.Settings_Update_StatusChecking, StatusSeverity.Info);
            return;
        }

        if (IsDownloading)
        {
            (StatusText, StatusSeverity) = (Strings.Format_Settings_Update_StatusDownloading(Progress), StatusSeverity.Info);
            return;
        }

        if (Stage == UpdateStage.Failed)
        {
            (StatusText, StatusSeverity) = (Strings.Format_Settings_Update_StatusFailed(Error ?? Strings.Settings_Update_StatusFailedDefault), StatusSeverity.Error);
            return;
        }

        if (Pending is { } pending
            && (Candidate is null || string.Equals(pending.Version, Candidate.Version.ToString(), StringComparison.Ordinal)))
        {
            (StatusText, StatusSeverity) = (Strings.Format_Settings_Update_StatusPendingExit(UpdatePresentation.FormatStoredVersion(pending.Version)), StatusSeverity.Success);
            InstallUpdateCommand.NotifyCanExecuteChanged();
        }
        else if (Candidate is { } candidate)
        {
            (StatusText, StatusSeverity) = (Strings.Format_Settings_Update_StatusAvailable(UpdatePresentation.DisplayVersion(candidate.Version)), StatusSeverity.Success);
            InstallUpdateCommand.NotifyCanExecuteChanged();
        }
        else
        {
            (StatusText, StatusSeverity) = (FormatLastCheck(Settings.LastCheckUtc), StatusSeverity.None);
        }
    }

    private static string FormatLastCheck(DateTimeOffset? lastCheckUtc)
    {
        if (lastCheckUtc is { } lastCheck)
        {
            var local = lastCheck.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
            return Strings.Format_Settings_Update_LastChecked(local);
        }

        return Strings.Settings_Update_LastCheckedNone;
    }
}
