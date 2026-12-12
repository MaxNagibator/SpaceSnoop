using KeepShell.Services;
using MahApps.Metro.IconPacks;
using KeepShell.Localization;
using System.ComponentModel;
using System.IO.Compression;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed record EnumOption<T>(
    T Value,
    string Label,
    PackIconLucideKind Kind = PackIconLucideKind.Circle,
    string? SegmentText = null,
    string? Tooltip = null) where T : struct, Enum
{
    public string Text => SegmentText ?? Label;

    public override string ToString()
    {
        return Label;
    }
}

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

    public SettingsSectionList Sections { get; } = CreateSections();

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

    public string AgentCliPathLabel => Strings.Format_Settings_Agent_CliPathLabel(_agentBackends.Current.CliName);

    public string AgentConsentLabel => Strings.Format_Settings_Agent_ConsentLabel(_agentBackends.Current.DisplayName);

    public string AgentConsentHint => Strings.Format_Settings_Agent_ConsentHint(_agentBackends.Current.DisplayName);

    public string AgentModelHint => _agentBackends.Current.ModelHint;

    public bool McpElevatedWarning => Mcp.Enabled && AdminElevation.IsElevated;

    public IReadOnlyList<SegmentOption> McpConnectFormats { get; } =
    [
        new(PackIconLucideKind.Braces, "JSON", Strings.Settings_McpFormat_JsonTip),
        new(PackIconLucideKind.Bot, "Claude Code", Strings.Settings_McpFormat_ClaudeTip),
        new(PackIconLucideKind.SquareTerminal, "Codex", Strings.Settings_McpFormat_CodexTip),
        new(PackIconLucideKind.SquareCode, "OpenCode", Strings.Settings_McpFormat_OpenCodeTip),
        new(PackIconLucideKind.Link, Strings.Settings_McpFormat_Endpoint, Strings.Settings_McpFormat_EndpointTip),
    ];

    public string McpEndpointUrl => $"http://127.0.0.1:{Mcp.Port}{AppDefaults.McpEndpointPath}";

    public string McpConnectSnippet => McpConnectSnippets.For(SelectedMcpFormatIndex, McpEndpointUrl, Mcp.Token);

    public IReadOnlyList<string> UpdateRepositoryPresets { get; } =
    [
        "MaxNagibator/SpaceSnoop",
        "TheVSAKeeper/SpaceSnoop",
    ];

    public string PageTitle => Strings.Settings_PageTitle;

    public string PageDescription => Strings.Settings_PageDescription;

    public IReadOnlyList<EnumOption<StartupPage>> StartupOptions => SettingsOptions.StartupPages;

    public IReadOnlyList<EnumOption<AppLanguage>> LanguageOptions { get; } =
    [
        new(AppLanguage.System, Strings.Language_System, Tooltip: Strings.Language_SystemTooltip),
        new(AppLanguage.English, Strings.Language_English, Tooltip: Strings.Language_EnglishTooltip),
        new(AppLanguage.Russian, Strings.Language_Russian, Tooltip: Strings.Language_RussianTooltip),
    ];

    public EnumOption<AppLanguage> SelectedLanguage
    {
        get => LanguageOptions.FirstOrDefault(option => option.Value == SavedLanguage) ?? LanguageOptions[0];
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            if (value.Value == SavedLanguage)
            {
                return;
            }

            _settings.SetEnum(SettingsKeys.UiLanguage, value.Value);
            OnPropertyChanged();
            RefreshResetAvailability();
            OfferLanguageRestart();
        }
    }

    private AppLanguage SavedLanguage => _settings.GetEnum(SettingsKeys.UiLanguage, AppLanguage.System);

    private void OfferLanguageRestart()
    {
        _settings.Flush();
        if (AppStorage.TryParseToml(_settings.FilePath) is not { } persisted ||
            !string.Equals(TomlSettingsFile.GetString(persisted, SettingsKeys.UiLanguage),
                SavedLanguage.ToString(), StringComparison.OrdinalIgnoreCase))
        {
            _dialogs.Error(Strings.Settings_Appearance_Language_Label, Strings.Settings_Appearance_Language_SaveFailed);
            return;
        }

        if (_dialogs.Confirm(Strings.Settings_Appearance_Language_Label, Strings.Settings_Appearance_Language_Restart))
        {
            App.RequestRestartOnExit();
            _lifetime.Shutdown();
        }
    }

    public IReadOnlyList<EnumOption<StartupAdminMode>> StartupAdminOptions => SettingsOptions.StartupAdminModes;

    public IReadOnlyList<EnumOption<DeleteMode>> DeleteModeOptions => SettingsOptions.DeleteModes;

    public IReadOnlyList<EnumOption<CompressionLevel>> CompressionOptions => SettingsOptions.CompressionLevels;

    public IReadOnlyList<EnumOption<GitFolderPromptChoice>> GitFolderOptions => SettingsOptions.GitFolders;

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
    }

    public static SettingsSectionList CreateSections()
    {
        return new(
            new SettingsSection(
                "appearance",
                Strings.Settings_Section_Appearance,
                PackIconLucideKind.Palette,
                Strings.Settings_Search_Appearance,
                [],
                static () => string.Join(' ', ThemeManager.Themes.Select(static theme => $"{theme.Key} {theme.DisplayName}"))),
            new SettingsSection(
                "startup",
                Strings.Settings_Section_Startup,
                PackIconLucideKind.Power,
                Strings.Settings_Search_Startup),
            new SettingsSection(
                "scan",
                Strings.Settings_Section_Scan,
                PackIconLucideKind.HardDrive,
                Strings.Settings_Search_Scan,
                [
                    new("parallel", Strings.Settings_Section_Scan_Parallel),
                    new("mft", Strings.Settings_Section_Scan_Mft),
                    new("memory", Strings.Settings_Section_Scan_Memory),
                    new("view", Strings.Settings_Section_Scan_View),
                ]),
            new SettingsSection(
                "sync",
                Strings.Settings_Section_Sync,
                PackIconLucideKind.FolderSync,
                Strings.Settings_Search_Sync,
                [
                    new("paths", Strings.Settings_Section_Sync_Paths),
                    new("recycle", Strings.Settings_Section_Sync_Recycle),
                    new("exclusions", Strings.Settings_Section_Sync_Exclusions),
                ]),
            new SettingsSection(
                "delete",
                Strings.Settings_Section_Delete,
                PackIconLucideKind.Trash2,
                Strings.Settings_Search_Delete),
            new SettingsSection(
                "archive",
                Strings.Settings_Section_Archive,
                PackIconLucideKind.FileArchive,
                Strings.Settings_Search_Archive),
            new SettingsSection(
                "update",
                Strings.Settings_Section_Update,
                PackIconLucideKind.Download,
                Strings.Settings_Search_Update),
            new SettingsSection(
                "storage",
                Strings.Settings_Section_Storage,
                PackIconLucideKind.Folder,
                Strings.Settings_Search_Storage),
            new SettingsSection(
                "mcp",
                Strings.Settings_Section_Mcp,
                PackIconLucideKind.Plug,
                Strings.Settings_Search_Mcp),
            new SettingsSection(
                "agent",
                Strings.Settings_Section_Agent,
                PackIconLucideKind.MessageCircle,
                Strings.Settings_Search_Agent));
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
