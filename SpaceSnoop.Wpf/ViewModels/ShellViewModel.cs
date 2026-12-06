using MahApps.Metro.IconPacks;
using System.ComponentModel;

namespace SpaceSnoop.Wpf.ViewModels;

public sealed partial class ShellViewModel : ShellViewModelBase, IAppNavigator
{
    private static readonly Dictionary<string, string> LegacyTitleToKey = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Сканирование"] = SectionKey.Scan,
        ["Синхронизация"] = SectionKey.Sync,
        ["Логи"] = SectionKey.Logs,
        ["О программе"] = SectionKey.About,
        ["Scan"] = SectionKey.Scan,
        ["Sync"] = SectionKey.Sync,
        ["Logs"] = SectionKey.Logs,
        ["About"] = SectionKey.About,
    };

    private NavigationItem _settingsItem = null!;

    private Dictionary<string, NavigationItem> _sectionByKey = new(StringComparer.OrdinalIgnoreCase);

    private readonly AgentPreferences _agent;

    private NavigationItem _chatItem = null!;

    private NavigationItem _logsItem = null!;

    private readonly ScanViewModel _scan;

    private readonly DeferredPage<CleanupPageViewModel> _cleanup;

    private readonly DeferredPage<OverviewViewModel> _overview;

    private readonly DeferredPage<ScheduleViewModel> _schedule;

    private readonly DeferredPage<SyncViewModel> _sync;

    private readonly DeferredPage<ChatViewModel> _chat;

    private readonly DeferredPage<LogsPageViewModel> _logs;

    private readonly DeferredPage<DiagnosticsPageViewModel> _diagnostics;

    private readonly DeferredPage<AboutViewModel> _about;

    private readonly DeferredPage<SettingsViewModel> _settingsPage;

    private NavigationItem _scanItem = null!;

    private NavigationItem _syncItem = null!;

    private readonly UpdateSettingsSectionViewModel? _updateSettings;
    private INotifyPropertyChanged? _observedRefresh;

    public bool IsNavigationLocked => _scan.IsExporting;

    public ToastHostViewModel Toasts { get; }

    public PerformanceHudViewModel Hud { get; }

    public ThemeSelectionViewModel Theme { get; }

    public ShellPreferences Preferences { get; }

    public UpdateBannerViewModel AppUpdate { get; }

    public bool IsElevated { get; } = AdminElevation.IsElevated;

    public string ElevationCaption => IsElevated
        ? LocalizationSource.Instance.Get("Shell.Elevation.Admin")
        : LocalizationSource.Instance.Get("Shell.Elevation.User");

    public string RefreshTooltip => CurrentPageRefresh?.RefreshTooltip ?? LocalizationSource.Instance.Get("Ui.TitleBar.RefreshTip");

    public override IPageHeader? EffectivePageHeader => Preferences.ShowPageHeader ? CurrentPageHeader : null;

    public string? CurrentSectionKey => Selected?.Key is { Length: > 0 } key ? key : null;

    public ShellViewModel(
        ThemeSelectionViewModel theme,
        ScanViewModel scan,
        DeferredPage<SyncViewModel> sync,
        DeferredPage<OverviewViewModel> overview,
        DeferredPage<ScheduleViewModel> schedule,
        DeferredPage<CleanupPageViewModel> cleanup,
        DeferredPage<ChatViewModel> chat,
        DeferredPage<LogsPageViewModel> logs,
        DeferredPage<DiagnosticsPageViewModel> diagnostics,
        DeferredPage<AboutViewModel> about,
        DeferredPage<SettingsViewModel> settingsPage,
        ModalHostViewModel modal,
        AgentPreferences agent,
        ShellPreferences preferences,
        UpdateBannerViewModel appUpdate,
        ToastHostViewModel toasts,
        PerformanceHudViewModel hud,
        AppNavigator navigator,
        UpdateSettingsSectionViewModel? updateSettings = null)
        : base(modal)
    {
        _scan = scan;
        _cleanup = cleanup;
        _overview = overview;
        _schedule = schedule;
        _sync = sync;
        _chat = chat;
        _logs = logs;
        _diagnostics = diagnostics;
        _about = about;
        _settingsPage = settingsPage;
        _updateSettings = updateSettings;
        Toasts = toasts;
        Hud = hud;
        Theme = theme;
        Preferences = preferences;
        Preferences.PropertyChanged += OnPreferencesPropertyChanged;
        AppUpdate = appUpdate;

        _scan.PropertyChanged += OnScanPropertyChanged;
        _agent = agent;
        _agent.PropertyChanged += OnAgentPreferencesChanged;

        BuildSections();
        ApplyChatSection();

        navigator.Attach(this);

        IsNavCollapsed = Preferences.NavCollapsed;
        Preferences.PropertyChanged += OnPreferencesChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
        Selected = ResolveStartupSection();
    }

    public override bool RequestClose()
    {
        AppUpdate.CancelDownload();
        _updateSettings?.RequestCancelDownload();
        return base.RequestClose();
    }

    public override async Task<bool> RequestCloseAsync()
    {
        await AppUpdate.CancelInstallAsync();

        if (_updateSettings is not null)
        {
            await _updateSettings.CancelInstallAsync();
        }

        return await base.RequestCloseAsync().ConfigureAwait(true);
    }

    public bool TryNavigate(string sectionKey)
    {
        if (IsNavigationLocked && !string.Equals(sectionKey, SectionKey.Scan, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!_sectionByKey.TryGetValue(ResolveAlias(sectionKey), out var item))
        {
            return false;
        }

        if (ReferenceEquals(item, _chatItem) && !Sections.Contains(_chatItem))
        {
            return false;
        }

        Selected = item;
        return true;
    }

    public void OpenSync(SyncProfile profile, ComparisonResult? comparison)
    {
        if (IsNavigationLocked)
        {
            return;
        }

        _sync.Value.ApplyProfile(profile, comparison);
        Selected = _syncItem;
    }

    public void AskAgent(string question)
    {
        if (IsNavigationLocked || !Sections.Contains(_chatItem))
        {
            return;
        }

        Selected = _chatItem;
        _chat.Value.PrepareQuestion(question);
    }

    protected override void OnSelectionChanged(NavigationItem? value)
    {
        if (IsNavigationLocked && !ReferenceEquals(value, _scanItem))
        {
            Selected = _scanItem;
            return;
        }

        if (value?.Content is DeferredPage deferred)
        {
            var page = deferred.Content;
            CurrentPageStatus = page as IPageStatus;
            CurrentPageHeader = page as IPageHeader;
            CurrentPageRefresh = page as IPageRefresh;
            if (_observedRefresh is not null)
            {
                _observedRefresh.PropertyChanged -= OnObservedRefreshPropertyChanged;
            }

            _observedRefresh = CurrentPageRefresh as INotifyPropertyChanged;
            if (_observedRefresh is not null)
            {
                _observedRefresh.PropertyChanged += OnObservedRefreshPropertyChanged;
            }

            OnPropertyChanged(nameof(RefreshTooltip));
        }

        StatusText = LocalizationSource.Instance.Get("Shell.Status.Ready");

        if (value?.Key is { Length: > 0 } key && Sections.Contains(value))
        {
            Preferences.LastPage = key;
        }
    }

    protected override void OnNavCollapsedChanged(bool value)
    {
        Preferences.NavCollapsed = value;
    }

    protected override void NavigateToSettings()
    {
        if (IsNavigationLocked)
        {
            return;
        }

        Selected = _settingsItem;
    }

    private void OnScanPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ScanViewModel.IsExporting))
        {
            OnPropertyChanged(nameof(IsNavigationLocked));
        }
    }

    private void OnPreferencesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellPreferences.NavCollapsed))
        {
            IsNavCollapsed = Preferences.NavCollapsed;
        }
    }

    private void ApplyChatSection()
    {
        var visible = Sections.Contains(_chatItem);

        if (_agent.Enabled == visible)
        {
            return;
        }

        if (_agent.Enabled)
        {
            Sections.Insert(Sections.IndexOf(_logsItem), _chatItem);
            return;
        }

        if (Selected == _chatItem)
        {
            Selected = Sections[0];
        }

        Sections.Remove(_chatItem);
    }

    private void OnAgentPreferencesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AgentPreferences.Enabled))
        {
            ApplyChatSection();
        }
    }

    private void OnPreferencesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not nameof(ShellPreferences.ShowPageHeader))
        {
            return;
        }

        OnPropertyChanged(nameof(EffectivePageHeader));
        OnPropertyChanged(nameof(ContentMargin));
    }

    private void OnLanguageChanged()
    {
        var selectedKey = Selected?.Key;
        BuildSections();
        ApplyChatSection();

        if (!string.IsNullOrEmpty(selectedKey) && _sectionByKey.TryGetValue(selectedKey, out var selectedItem))
        {
            try
            {
                Selected = selectedItem;
            }
            catch (ObjectDisposedException)
            {
                // A disposed test ServiceProvider may keep ShellViewModel weakly alive until GC runs.
                return;
            }
        }

        StatusText = LocalizationSource.Instance.Get("Shell.Status.Ready");
        OnPropertyChanged(nameof(ElevationCaption));
        OnPropertyChanged(nameof(RefreshTooltip));
        OnPropertyChanged(nameof(CurrentPageHeader));
        OnPropertyChanged(nameof(EffectivePageHeader));
    }

    private void OnObservedRefreshPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(IPageRefresh.RefreshTooltip))
        {
            OnPropertyChanged(nameof(RefreshTooltip));
        }
    }

    private void BuildSections()
    {
        var scanItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Scan"), PackIconLucideKind.HardDrive, _scan, key: SectionKey.Scan);
        var syncItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Sync"), PackIconLucideKind.FolderSync, _sync, key: SectionKey.Sync)
        {
            KeepAlive = true,
        };

        var overviewItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Overview"), PackIconLucideKind.LayoutGrid, _overview, key: SectionKey.Overview);
        var scheduleItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Schedule"), PackIconLucideKind.CalendarClock, _schedule, key: SectionKey.Schedule);
        var cleanupItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Cleanup"), PackIconLucideKind.Trash2, _cleanup, key: SectionKey.Cleanup);
        var logsItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Logs"), PackIconLucideKind.ScrollText, _logs, key: SectionKey.Logs)
        {
            StartsGroup = true,
        };

        var performanceItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.Diagnostics"), PackIconLucideKind.Gauge, _diagnostics, key: SectionKey.Performance);
        var aboutItem = new NavigationItem(LocalizationSource.Instance.Get("Shell.Nav.About"), PackIconLucideKind.Info, _about, key: SectionKey.About);

        _chatItem = new(LocalizationSource.Instance.Get("Shell.Nav.Chat"), PackIconLucideKind.MessageCircle, _chat, key: SectionKey.Chat);
        _settingsItem = new(LocalizationSource.Instance.Get("Shell.Nav.Settings"), PackIconLucideKind.Settings, _settingsPage, key: SectionKey.Settings);
        _logsItem = logsItem;
        _scanItem = scanItem;
        _syncItem = syncItem;

        Sections.Clear();
        Sections.Add(scanItem);
        Sections.Add(syncItem);
        Sections.Add(overviewItem);
        Sections.Add(scheduleItem);
        Sections.Add(cleanupItem);
        Sections.Add(logsItem);
        Sections.Add(performanceItem);
        Sections.Add(aboutItem);

        _sectionByKey = new[]
            {
                scanItem, syncItem, overviewItem, scheduleItem, cleanupItem, _chatItem, logsItem, performanceItem, aboutItem, _settingsItem,
            }
            .ToDictionary(static item => item.Key, StringComparer.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private Task RestartAsAdmin()
    {
        return _scan.RestartPrompt.RunAsync();
    }

    private NavigationItem ResolveStartupSection()
    {
        var target = Preferences.StartupPage switch
        {
            StartupPage.Scan => FindSectionByKey(SectionKey.Scan),
            StartupPage.Sync => FindSectionByKey(SectionKey.Sync),
            StartupPage.Logs => FindSectionByKey(SectionKey.Logs),
            StartupPage.LastUsed => FindSectionByLastPage(Preferences.LastPage),
            _ => null,
        };

        return target is not null && Sections.Contains(target) ? target : Sections[0];
    }

    private NavigationItem? FindSectionByKey(string key)
    {
        return _sectionByKey.GetValueOrDefault(ResolveAlias(key));
    }

    private string ResolveAlias(string key)
    {
        if (!string.Equals(key, SectionKey.Docker, StringComparison.OrdinalIgnoreCase))
        {
            return key;
        }

        _cleanup.Value.ActivateDocker();

        return SectionKey.Cleanup;
    }

    private NavigationItem? FindSectionByLastPage(string? lastPage)
    {
        if (string.IsNullOrEmpty(lastPage))
        {
            return null;
        }

        if (_sectionByKey.TryGetValue(ResolveAlias(lastPage), out var item))
        {
            return item;
        }

        if (LegacyTitleToKey.TryGetValue(lastPage, out var legacyKey))
        {
            return _sectionByKey.GetValueOrDefault(legacyKey);
        }

        return null;
    }
}
