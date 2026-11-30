using KeepShell.Services;
using KeepShell.Updates;
using System.Runtime.InteropServices;
using System.Text;

namespace SpaceSnoop.Wpf.ViewModels.About;

public sealed partial class AboutViewModel : ObservableObject, IPageHeader, IDisposable
{
    private static readonly BuildBadge Badge = BuildBadge.Build(
        BuildStamp.Read(Environment.ProcessPath, AppInfo.InformationalVersion),
        AppInfo.InformationalVersion,
        AppStorage.PortableDirectory,
        "отметки сборки рядом нет, поэтому коммит и дата неизвестны");

    private readonly ErrorReportService _errorReports;
    private readonly IUpdateCoordinator _coordinator;
    private readonly IUpdateRepositoryProvider _repositoryProvider;
    private readonly UpdateSettingsSectionViewModel _updater;
    private readonly IAppNavigator _navigator;
    private readonly ToastNotifier _notifier;
    private readonly IClipboardService _clipboard;
    private readonly IShellLauncher _shell;
    private readonly IUiDispatcher _dispatcher;
    private readonly ILogger<AboutViewModel> _logger;

    private bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChangelog))]
    private IReadOnlyList<ReleaseChangelogEntry> _changelogEntries = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasChangelogStatus))]
    private string _changelogStatus = string.Empty;

    [ObservableProperty]
    private bool _isChangelogLoading;

    public AboutViewModel(
        ErrorReportService errorReports,
        IUpdateCoordinator coordinator,
        IUpdateRepositoryProvider repositoryProvider,
        UpdateSettingsSectionViewModel updater,
        IAppNavigator navigator,
        ToastNotifier notifier,
        IClipboardService clipboard,
        IShellLauncher shell,
        IUiDispatcher dispatcher,
        ILogger<AboutViewModel> logger)
    {
        _errorReports = errorReports;
        _coordinator = coordinator;
        _repositoryProvider = repositoryProvider;
        _updater = updater;
        _navigator = navigator;
        _notifier = notifier;
        _clipboard = clipboard;
        _shell = shell;
        _dispatcher = dispatcher;
        _logger = logger;

        _coordinator.Changed += OnCoordinatorChanged;
        SyncChangelogFromCoordinator();
    }

    public string AppName => AppInfo.Name;

    public string Version => AppInfo.Version;

    public string BuildInfo => Badge.Value;

    public string BuildInfoTooltip => Badge.Tooltip;

    public string RepoSlug => _repositoryProvider.Slug;

    public string Tagline => "Шнырь по твоим накопителям – покажет, где залёг весь хлам";

    public string DotNetVersion => RuntimeInformation.FrameworkDescription;

    public string OperatingSystem => RuntimeInformation.OSDescription;

    public string Architecture => RuntimeInformation.ProcessArchitecture.ToString();

    public bool IsElevated { get; } = AdminElevation.IsElevated;

    public string ElevationCaption => IsElevated
        ? "Админ на борту – шныряем где угодно"
        : "Обычный режим – за пару дверей не пустят, запусти от админа для полного шныряния";

    public string PageTitle => "О программе";

    public string PageDescription => "Что за шнырь, что у него под капотом и куда бежать, если что-то сломалось.";

    public UpdateSettingsSectionViewModel Updater => _updater;

    public bool HasChangelog => ChangelogEntries.Count > 0;

    public bool HasChangelogStatus => !string.IsNullOrWhiteSpace(ChangelogStatus);

    public string RepositoryUrl => $"https://github.com/{RepoSlug}";

    public string ReleasesUrl => $"https://github.com/{RepoSlug}/releases";

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _coordinator.Changed -= OnCoordinatorChanged;
    }

    internal void ApplyChangelogForAutomation(IReadOnlyList<ReleaseChangelogEntry> entries)
    {
        ChangelogEntries = entries;
        ChangelogStatus = HasChangelog ? string.Empty : "Релизы не найдены";
    }

    [RelayCommand]
    private Task LoadChangelogAsync()
    {
        return HasChangelog || IsChangelogLoading ? Task.CompletedTask : FetchChangelogAsync();
    }

    [RelayCommand]
    private Task ReloadChangelogAsync()
    {
        return IsChangelogLoading ? Task.CompletedTask : FetchChangelogAsync();
    }

    [RelayCommand]
    private void OpenSection(string? sectionKey)
    {
        if (string.IsNullOrWhiteSpace(sectionKey))
        {
            return;
        }

        if (!navigatorTryNavigate(sectionKey) && string.Equals(sectionKey, SectionKey.Chat, StringComparison.OrdinalIgnoreCase))
        {
            _navigator.TryNavigate(SectionKey.Settings);
        }

        bool navigatorTryNavigate(string key) => _navigator.TryNavigate(key);
    }

    [RelayCommand]
    private void OpenRepository()
    {
        OpenUrl(RepositoryUrl);
    }

    [RelayCommand]
    private void OpenReleases()
    {
        OpenUrl(ReleasesUrl);
    }

    [RelayCommand]
    private void OpenReleaseUrl(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url))
        {
            OpenUrl(url);
        }
    }

    [RelayCommand]
    private void ReportIssue()
    {
        try
        {
            var payload = _errorReports.Build(null, "Отчёт из раздела «О программе»");
            var copied = _clipboard.TrySetText(payload.LogClipboard);

            if (!_shell.Open(payload.IssueUrl))
            {
                _notifier.Notify("Не удалось открыть форму отчёта в браузере.", StatusSeverity.Warning);
                return;
            }

            _notifier.Notify(
                copied
                    ? "Хвост журнала скопирован в буфер обмена – вставьте его в открывшуюся форму."
                    : "Форма отчёта открыта, но скопировать журнал в буфер обмена не удалось.",
                copied ? StatusSeverity.Info : StatusSeverity.Warning);
        }
        catch (Exception ex)
        {
            _logger.ReportFormFailed(ex);
            _notifier.Notify("Не удалось подготовить отчёт об ошибке.", StatusSeverity.Error);
        }
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        var text = new StringBuilder()
            .AppendLine($"{AppName} {Version}")
            .AppendLine($"Сборка: {BuildInfoTooltip}")
            .AppendLine($".NET: {DotNetVersion}")
            .AppendLine($"ОС: {OperatingSystem}")
            .AppendLine($"Архитектура: {Architecture}")
            .Append($"Права: {(IsElevated ? "Администратор" : "Обычный режим")}")
            .ToString();

        if (_clipboard.TrySetText(text))
        {
            _notifier.Notify("Сведения об окружении скопированы в буфер обмена.", StatusSeverity.Success);
            return;
        }

        _notifier.Notify("Не удалось скопировать сведения об окружении в буфер обмена.", StatusSeverity.Warning);
    }

    private async Task FetchChangelogAsync()
    {
        try
        {
            IsChangelogLoading = true;
            ChangelogStatus = "Загружаем историю изменений…";

            var entries = await _coordinator.LoadChangelogAsync(CancellationToken.None).ConfigureAwait(true);

            ChangelogEntries = entries;
            ChangelogStatus = HasChangelog ? string.Empty : "Релизы не найдены";
        }
        catch (UpdateException ex) when (ex.IsRateLimited)
        {
            ChangelogStatus = "GitHub временно ограничил запросы – историю изменений можно будет загрузить через час";
            _logger.UpdateChangelogFailed(ex);
        }
        catch (Exception ex)
        {
            ChangelogStatus = "Не удалось загрузить историю изменений";
            _logger.UpdateChangelogFailed(ex);
        }
        finally
        {
            IsChangelogLoading = false;
        }
    }

    private void OnCoordinatorChanged(object? sender, EventArgs e)
    {
        _dispatcher.Invoke(SyncChangelogFromCoordinator);
    }

    private void SyncChangelogFromCoordinator()
    {
        if (_coordinator.Changelog.Count > 0)
        {
            ChangelogEntries = _coordinator.Changelog;
            ChangelogStatus = string.Empty;
        }
    }

    private void OpenUrl(string url)
    {
        _shell.Open(url);
    }
}
