using KeepShell.Services;
using MahApps.Metro.IconPacks;
using System.ComponentModel;
using System.IO.Compression;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed partial class SettingsViewModel : ObservableObject, IPageHeader
{
    private readonly ISettingsStore _settings;
    private readonly IDialogService _dialogs;
    private readonly AgentBackends _agentBackends;
    private readonly IClipboardService _clipboard;
    private readonly IShellLauncher _shell;
    private readonly IApplicationLifetime _lifetime;
    private readonly ToastNotifier _notifier;
    private readonly ILogger<SettingsViewModel> _logger;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(McpConnectSnippet))]
    private int _selectedMcpFormatIndex;

    public IReadOnlyDictionary<string, SettingsResetPlan> ResetPlans { get; }

    public IReadOnlyDictionary<string, SettingsResetField> ResetFields { get; }

    [ObservableProperty]
    private SettingsSectionList _sections = CreateSections();

    [ObservableProperty]
    private IReadOnlyList<SegmentOption> _mcpConnectFormats = BuildMcpConnectFormats();

    public ThemeSelectionViewModel Theme { get; }
    public ThemePacksViewModel ThemePacks { get; }

    public ShellPreferences Shell { get; }

    public OperationPreferences Operations { get; }

    public ScanPreferences Scan { get; }

    public UpdateSettingsSectionViewModel Updater { get; }

    public McpPreferences Mcp { get; }

    public McpServerController McpServer { get; }

    public AgentPreferences Agent { get; }

    public AgentModelSelector AgentModel { get; }

    public IReadOnlyList<SegmentOption> AgentBackendOptions => SettingsOptions.AgentBackends;

    public int SelectedAgentBackendIndex
    {
        get => AgentBackendChoice.Order.IndexOf(Agent.Backend);
        set
        {
            if (value < 0 || value >= AgentBackendChoice.Order.Length || AgentBackendChoice.Order[value] == Agent.Backend)
            {
                return;
            }

            Agent.Backend = AgentBackendChoice.Order[value];
            NotifyAgentBackendChanged();
        }
    }

    public string AgentCliPathLabel => LocalizationSource.Instance.Format("Settings.Agent.CliPathLabel", _agentBackends.Current.CliName);

    public string AgentConsentLabel => LocalizationSource.Instance.Format("Settings.Agent.ConsentLabel", _agentBackends.Current.DisplayName);

    public string AgentConsentHint => LocalizationSource.Instance.Format("Settings.Agent.ConsentHint", _agentBackends.Current.DisplayName);

    public string AgentModelHint => _agentBackends.Current.ModelHint;

    public bool McpElevatedWarning => Mcp.Enabled && AdminElevation.IsElevated;

    public string McpEndpointUrl => $"http://127.0.0.1:{Mcp.Port}{AppDefaults.McpEndpointPath}";

    public string McpConnectSnippet => McpConnectSnippets.For(SelectedMcpFormatIndex, McpEndpointUrl, Mcp.Token);

    public IReadOnlyList<string> UpdateRepositoryPresets { get; } =
    [
        "MaxNagibator/SpaceSnoop",
        "TheVSAKeeper/SpaceSnoop",
    ];

    public string PageTitle => LocalizationSource.Instance.Get("Settings.PageTitle");

    public string PageDescription => LocalizationSource.Instance.Get("Settings.PageDescription");

    public IReadOnlyList<EnumOption<AppLanguage>> LanguageOptions => SettingsOptions.Languages;

    public IReadOnlyList<EnumOption<StartupPage>> StartupOptions => SettingsOptions.StartupPages;

    public IReadOnlyList<EnumOption<StartupAdminMode>> StartupAdminOptions => SettingsOptions.StartupAdminModes;

    public IReadOnlyList<EnumOption<DeleteMode>> DeleteModeOptions => SettingsOptions.DeleteModes;

    public IReadOnlyList<EnumOption<CompressionLevel>> CompressionOptions => SettingsOptions.CompressionLevels;

    public IReadOnlyList<EnumOption<GitFolderPromptChoice>> GitFolderOptions => SettingsOptions.GitFolders;

    public EnumOption<AppLanguage> SelectedLanguageOption
    {
        get => LanguageOptions.FirstOrDefault(o => o.Value == Shell.Language) ?? LanguageOptions[0];
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (value.Value != Shell.Language)
            {
                Shell.Language = value.Value;
                OnPropertyChanged();
            }
        }
    }

    public EnumOption<StartupPage> SelectedStartupOption
    {
        get => StartupOptions.First(o => o.Value == Shell.StartupPage);
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (value.Value != Shell.StartupPage)
            {
                Shell.StartupPage = value.Value;
                OnPropertyChanged();
            }
        }
    }

    public EnumOption<StartupAdminMode> SelectedStartupAdminOption
    {
        get => StartupAdminOptions.FirstOrDefault(o => o.Value == Shell.StartupAdmin) ?? StartupAdminOptions[0];
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (value.Value != Shell.StartupAdmin)
            {
                Shell.StartupAdmin = value.Value;
                OnPropertyChanged();
            }
        }
    }

    public EnumOption<DeleteMode> SelectedDeleteModeOption
    {
        get => DeleteModeOptions.First(o => o.Value == Operations.DeleteMode);
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (value.Value != Operations.DeleteMode)
            {
                Operations.DeleteMode = value.Value;
                OnPropertyChanged();
            }
        }
    }

    public EnumOption<CompressionLevel> SelectedCompressionOption
    {
        get => CompressionOptions.First(o => o.Value == Operations.ArchiveCompression);
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (value.Value != Operations.ArchiveCompression)
            {
                Operations.ArchiveCompression = value.Value;
                OnPropertyChanged();
            }
        }
    }

    public EnumOption<GitFolderPromptChoice> SelectedGitFolderOption
    {
        get => GitFolderOptions.First(o => o.Value == _settings.GetEnum(SettingsKeys.SyncGitFolders, GitFolderPromptChoice.Ask));
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            _settings.SetEnum(SettingsKeys.SyncGitFolders, value.Value);
            OnPropertyChanged();
            RefreshResetAvailability();
        }
    }

    public SettingsViewModel(
        ThemeSelectionViewModel theme,
        ThemePacksViewModel themePacks,
        ShellPreferences shell,
        OperationPreferences operations,
        ScanPreferences scan,
        UpdateSettingsSectionViewModel updater,
        McpPreferences mcp,
        McpServerController mcpServer,
        AgentPreferences agent,
        AgentModelSelector agentModels,
        AgentBackends agentBackends,
        ISettingsStore settings,
        IDialogService dialogs,
        IClipboardService clipboard,
        IShellLauncher shellLauncher,
        IApplicationLifetime lifetime,
        ToastNotifier notifier,
        ILogger<SettingsViewModel> logger)
    {
        Agent = agent;
        AgentModel = agentModels;
        _agentBackends = agentBackends;
        Theme = theme;
        ThemePacks = themePacks;
        Shell = shell;
        Operations = operations;
        Scan = scan;
        Updater = updater;
        Mcp = mcp;
        McpServer = mcpServer;
        _settings = settings;
        _dialogs = dialogs;
        _clipboard = clipboard;
        _shell = shellLauncher;
        _lifetime = lifetime;
        _notifier = notifier;
        _logger = logger;

        ResetPlans = SettingsResetCatalog.Build(
            theme,
            shell,
            scan,
            operations,
            updater,
            mcp,
            agent,
            settings,
            ResetField);

        SettingsResetCatalog.EnsureExhaustive(Sections, ResetPlans);

        ResetFields = ResetPlans.Values
            .SelectMany(plan => plan.Fields)
            .ToDictionary(field => field.Key, StringComparer.Ordinal);

        Theme.PropertyChanged += OnThemePropertyChanged;
        Mcp.PropertyChanged += OnMcpPropertyChanged;
        Shell.PropertyChanged += OnPreferencesPropertyChanged;
        Scan.PropertyChanged += OnPreferencesPropertyChanged;
        Operations.PropertyChanged += OnPreferencesPropertyChanged;
        Updater.PropertyChanged += OnPreferencesPropertyChanged;
        Agent.PropertyChanged += OnPreferencesPropertyChanged;

        Sections.Restore(settings.GetStringValue(SettingsKeys.SettingsSection));
        Sections.PropertyChanged += OnSectionsPropertyChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
    }

    public static SettingsSectionList CreateSections()
    {
        return SettingsSections.Create();
    }

    private void OnSectionsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SettingsSectionList.SelectedPath) && Sections.SelectedPath is { Length: > 0 } path)
        {
            _settings.SetValue(SettingsKeys.SettingsSection, path);
        }
    }

    private void OnMcpPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshResetAvailability();

        if (e.PropertyName is nameof(McpPreferences.Port) or nameof(McpPreferences.Token))
        {
            OnPropertyChanged(nameof(McpEndpointUrl));
            OnPropertyChanged(nameof(McpConnectSnippet));
        }

        if (e.PropertyName == nameof(McpPreferences.Enabled))
        {
            OnPropertyChanged(nameof(McpElevatedWarning));
        }
    }

    private void OnThemePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshResetAvailability();
    }

    private void OnLanguageChanged()
    {
        var selectedPath = Sections.SelectedPath;
        Sections.PropertyChanged -= OnSectionsPropertyChanged;
        var updatedSections = CreateSections();
        updatedSections.Restore(selectedPath);
        updatedSections.PropertyChanged += OnSectionsPropertyChanged;
        Sections = updatedSections;

        var formatIndex = SelectedMcpFormatIndex;
        McpConnectFormats = BuildMcpConnectFormats();
        if (formatIndex >= 0 && formatIndex < McpConnectFormats.Count)
        {
            SelectedMcpFormatIndex = formatIndex;
        }

        OnPropertyChanged(nameof(SelectedMcpFormatIndex));
        OnPropertyChanged(nameof(AgentBackendOptions));
        OnPropertyChanged(nameof(SelectedAgentBackendIndex));

        foreach (var field in ResetFields.Values)
        {
            field.RefreshLanguage();
        }

        foreach (var plan in ResetPlans.Values)
        {
            plan.RefreshLanguage();
        }

        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        NotifyDerivedOptions();
    }

    private static IReadOnlyList<SegmentOption> BuildMcpConnectFormats()
    {
        return
        [
            new(PackIconLucideKind.Braces, "JSON", LocalizationSource.Instance.Get("Settings.McpFormat.JsonTip")),
            new(PackIconLucideKind.Bot, "Claude Code", LocalizationSource.Instance.Get("Settings.McpFormat.ClaudeTip")),
            new(PackIconLucideKind.SquareTerminal, "Codex", LocalizationSource.Instance.Get("Settings.McpFormat.CodexTip")),
            new(PackIconLucideKind.SquareCode, "OpenCode", LocalizationSource.Instance.Get("Settings.McpFormat.OpenCodeTip")),
            new(PackIconLucideKind.Link, LocalizationSource.Instance.Get("Settings.McpFormat.Endpoint"), LocalizationSource.Instance.Get("Settings.McpFormat.EndpointTip")),
        ];
    }

    private void NotifyAgentBackendChanged()
    {
        OnPropertyChanged(nameof(SelectedAgentBackendIndex));
        OnPropertyChanged(nameof(AgentCliPathLabel));
        OnPropertyChanged(nameof(AgentModelHint));
        OnPropertyChanged(nameof(AgentConsentLabel));
        OnPropertyChanged(nameof(AgentConsentHint));
    }

    [RelayCommand]
    private void CopyMcpConnection()
    {
        _clipboard.TrySetText(McpConnectSnippet);
    }
}
