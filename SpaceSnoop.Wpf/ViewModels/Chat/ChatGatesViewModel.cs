using System.ComponentModel;

namespace SpaceSnoop.Wpf.ViewModels.Chat;

public sealed partial class ChatGatesViewModel : ObservableObject
{
    private readonly AgentBackends _backends;
    private readonly AgentPreferences _preferences;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger _logger;
    private readonly ChatHistoryViewModel _history;
    private readonly Func<bool> _isBusy;
    private readonly Action _cancelActiveTurn;

    private bool _detectStarted;
    private int _detectGeneration;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCliMissingBanner), nameof(ShowConsentBanner), nameof(ShowMcpBanner), nameof(CanChat), nameof(ShowShellBanner))]
    private AgentCliInfo? _cliInfo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCliMissingBanner), nameof(ShowShellBanner))]
    private bool _isDetectingCli;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CliMissingTitle), nameof(CliMissingText), nameof(HasAlternativeCli), nameof(AlternativeCliText), nameof(SwitchToAlternativeText), nameof(ShowInstallHints))]
    private AgentBackendChoice? _backendChoice;

    [ObservableProperty]
    private ChatPendingNavigation? _pendingNavigation;

    public event Action<string>? NavigationRequested;

    public AgentModelSelector AgentModel { get; }

    public McpPreferences Mcp { get; }

    public McpServerController McpServer { get; }

    public bool ShowCliMissingBanner => !IsDetectingCli && CliInfo is null;

    public bool ShowConsentBanner => !IsDetectingCli && CliInfo is not null && !_preferences.Consent;

    public bool ShowMcpBanner => !IsDetectingCli && CliInfo is not null && _preferences.Consent && !McpReady;

    public bool CanChat => !IsDetectingCli && CliInfo is not null && _preferences.Consent && McpReady;

    public bool MutationsAllowed => Mcp.AllowMutations;

    public string BackendName => Backend.DisplayName;

    public string DetectingCliText => Strings.Chat_Gate_Detecting;

    public string DetectingCliHint => Strings.Format_Chat_Gate_DetectingHint(Backend.DisplayName);

    public string CliMissingTitle => BackendChoice is { NothingFound: true }
        ? Strings.Chat_Gate_CliNotFoundGeneric
        : Strings.Format_Chat_Gate_CliNotFoundNamed(Backend.DisplayName);

    public string CliMissingText => BackendChoice is { NothingFound: true }
        ? Strings.Chat_Gate_CliMissingGeneric
        : Strings.Format_Chat_Gate_CliMissingNamed(Backend.DisplayName, Backend.MissingCliHint);

    public bool ShowInstallHints => BackendChoice is { NothingFound: true };

    public string InstallHintsText => string.Join(Environment.NewLine, _backends.All.Select(item => $"{item.DisplayName}: {item.MissingCliHint}"));

    public bool HasAlternativeCli => SuggestedBackend is not null;

    public string AlternativeCliText => SuggestedBackend is { } suggested
        ? Strings.Format_Chat_Gate_SwitchAvailable(suggested.DisplayName, DescribeShell(suggested))
        : string.Empty;

    public string SwitchToAlternativeText => SuggestedBackend is { } suggested ? Strings.Format_Chat_Gate_SwitchButton(suggested.DisplayName) : string.Empty;

    public IReadOnlyList<AgentBackendOption> BackendOptions { get; }

    public AgentBackendOption SelectedBackendOption
    {
        get => BackendOptions.FirstOrDefault(option => option.Kind == _preferences.Backend) ?? BackendOptions[0];

        set
        {
            if (value is null || value.Kind == _preferences.Backend)
            {
                return;
            }

            _preferences.Backend = value.Kind;
        }
    }

    public string ConsentText => Strings.Format_Chat_Gate_Consent(Backend.DisplayName);

    public bool ShowShellBanner => Backend.HasBuiltInShell && CanChat;

    public string ShellNotice => Strings.Format_Chat_Gate_ShellFull(Backend.DisplayName, AgentPersona.Name);

    public string ShellNoticeShort => Strings.Format_Chat_Gate_ShellShort(Backend.DisplayName, AgentPersona.NameGenitive);

    public string MutationsNoticeShort => Strings.Format_Chat_Gate_MutationsShort(AgentPersona.Name);

    public string MutationsNotice => Strings.Format_Chat_Gate_MutationsFull(AgentPersona.Name);

    public string EmptyStateHint => MutationsAllowed ? AgentPersona.MutationsNote : AgentPersona.ReadOnlyNote;

    private IAgentBackend Backend => _backends.Current;

    private IAgentBackend? SuggestedBackend => BackendChoice?.Suggested is { } kind
        ? _backends.All.FirstOrDefault(item => item.Kind == kind)
        : null;

    private bool McpReady => Mcp.Enabled && McpServer.IsRunning && !string.IsNullOrWhiteSpace(Mcp.Token);

    internal ChatGatesViewModel(
        AgentBackends backends,
        AgentPreferences preferences,
        AgentModelSelector agentModel,
        McpPreferences mcp,
        McpServerController mcpServer,
        IUiDispatcher uiDispatcher,
        ILogger logger,
        ChatHistoryViewModel history,
        Func<bool> isBusy,
        Action cancelActiveTurn)
    {
        _backends = backends;
        _preferences = preferences;
        _uiDispatcher = uiDispatcher;
        _logger = logger;
        _history = history;
        _isBusy = isBusy;
        _cancelActiveTurn = cancelActiveTurn;
        AgentModel = agentModel;
        Mcp = mcp;
        McpServer = mcpServer;
        BackendOptions = [.. backends.All.Select(item => new AgentBackendOption(item.Kind, item.DisplayName, DescribeBackend(item)))];

        _preferences.PropertyChanged += OnGateSourceChanged;
        Mcp.PropertyChanged += OnGateSourceChanged;
        McpServer.PropertyChanged += OnGateSourceChanged;
    }

    internal async Task EnsureDetectedAsync()
    {
        if (_detectStarted)
        {
            return;
        }

        _detectStarted = true;
        await DetectCliAsync();
    }

    internal void OnNavigationDeferred(string sectionKey)
    {
        if (ChatPendingNavigation.For(sectionKey) is not { } pending)
        {
            return;
        }

        PendingNavigation = pending;
        _logger.AgentNavigationDeferred(pending.Page);
    }

    /// <summary>
    /// Понижение доступа посреди хода: чат выключили целиком или отозвали согласие на отправку данных
    /// поставщику модели. И то и другое обязано остановить идущий ход – иначе баннер говорит
    /// «согласие отозвано», а ответ на уже отправленное сообщение всё равно доедет до истории.
    /// </summary>
    private static bool CancelsActiveTurn(string? propertyName, AgentPreferences preferences)
    {
        return propertyName switch
        {
            nameof(AgentPreferences.Enabled) => !preferences.Enabled,
            nameof(AgentPreferences.Consent) => !preferences.Consent,
            _ => false,
        };
    }

    private void OnGateSourceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, _preferences))
        {
            if (CancelsActiveTurn(e.PropertyName, _preferences))
            {
                _cancelActiveTurn();
            }

            if (e.PropertyName == nameof(AgentPreferences.Backend))
            {
                SwitchBackend();
                return;
            }
        }

        if (ReferenceEquals(sender, Mcp) && e.PropertyName == nameof(McpPreferences.AllowMutations) && !Backend.SendsSystemPromptEachTurn)
        {
            _history.DropSession(_isBusy());
        }

        _uiDispatcher.Invoke(NotifyGatesChanged);
    }

    [RelayCommand]
    private async Task RecheckCliAsync()
    {
        foreach (var item in _backends.All)
        {
            item.InvalidateDetection();
        }

        await DetectCliAsync();
    }

    [RelayCommand]
    private void SwitchToAlternative()
    {
        if (BackendChoice?.Suggested is not { } suggested)
        {
            return;
        }

        _preferences.Backend = suggested;
    }

    [RelayCommand]
    private void OpenPendingPage()
    {
        if (PendingNavigation is not { } pending)
        {
            return;
        }

        PendingNavigation = null;
        NavigationRequested?.Invoke(pending.Key);
    }

    [RelayCommand]
    private void DismissPendingPage()
    {
        PendingNavigation = null;
    }

    private async Task DetectCliAsync()
    {
        var backend = Backend;
        var generation = ++_detectGeneration;

        IsDetectingCli = true;

        try
        {
            var (info, choice) = await ProbeAsync(backend);

            if (generation == _detectGeneration)
            {
                CliInfo = info;
                BackendChoice = choice;
            }

            if (info is not null && generation == _detectGeneration)
            {
                await AgentModel.EnsureModelsAsync();
            }
        }
        finally
        {
            if (generation == _detectGeneration)
            {
                IsDetectingCli = false;
            }
        }
    }

    private async Task<(AgentCliInfo? Cli, AgentBackendChoice? Choice)> ProbeAsync(IAgentBackend backend)
    {
        var cli = await Task.Run(() => Detect(backend), CancellationToken.None);

        if (cli is not null)
        {
            return (cli, null);
        }

        var others = _backends.All
            .Where(item => item.Kind != backend.Kind)
            .Select(item => Task.Run(() => new AgentBackendProbe(item.Kind, Detect(item)), CancellationToken.None));

        var probes = await Task.WhenAll(others);

        return (null, AgentBackendChoice.From(backend.Kind, [new(backend.Kind, null), .. probes]));
    }

    private AgentCliInfo? Detect(IAgentBackend backend)
    {
        try
        {
            var cli = backend.Detect();
            if (cli is null)
            {
                _logger.AgentCliMissing(backend.DisplayName);
            }
            else
            {
                _logger.AgentCliDetected(cli.ExecutablePath, cli.Version);
            }

            return cli;
        }
        catch (Exception exception)
        {
            _logger.AgentCliDetectionFailed(exception, backend.DisplayName);
            return null;
        }
    }

    [RelayCommand]
    private void GrantConsent()
    {
        _preferences.Consent = true;
        _logger.AgentConsentGranted();
    }

    [RelayCommand]
    private void EnableMcp()
    {
        Mcp.Enabled = true;
    }

    private void SwitchBackend()
    {
        _cancelActiveTurn();
        _history.DropSession(_isBusy());
        _logger.AgentBackendChanged(Backend.DisplayName);

        _uiDispatcher.Invoke(ReloadBackend);
    }

    private void ReloadBackend()
    {
        NotifyGatesChanged();
        NotifyBackendChanged();

        if (_detectStarted)
        {
            _ = DetectCliAsync();
        }
    }

    private void NotifyBackendChanged()
    {
        OnPropertyChanged(nameof(BackendName));
        OnPropertyChanged(nameof(DetectingCliHint));
        OnPropertyChanged(nameof(CliMissingTitle));
        OnPropertyChanged(nameof(CliMissingText));
        OnPropertyChanged(nameof(ConsentText));
        OnPropertyChanged(nameof(ShowShellBanner));
        OnPropertyChanged(nameof(ShellNotice));
        OnPropertyChanged(nameof(ShellNoticeShort));
        OnPropertyChanged(nameof(SelectedBackendOption));
    }

    private static string DescribeShell(IAgentBackend backend)
    {
        return backend.HasBuiltInShell
            ? Strings.Format_Chat_Gate_ShellAppend(backend.DisplayName, AgentPersona.Name)
            : string.Empty;
    }

    private void NotifyGatesChanged()
    {
        OnPropertyChanged(nameof(ShowConsentBanner));
        OnPropertyChanged(nameof(ShowMcpBanner));
        OnPropertyChanged(nameof(CanChat));
        OnPropertyChanged(nameof(ShowShellBanner));
        OnPropertyChanged(nameof(MutationsAllowed));
        OnPropertyChanged(nameof(EmptyStateHint));
    }

    private static string DescribeBackend(IAgentBackend backend)
    {
        return Strings.Format_Chat_Gate_AlternativeTip(backend.CliName, DescribeShell(backend));
    }
}
