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
        Strings.About_BuildBadgeMissing);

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

    public string Tagline => Strings.About_Tagline;

    public string DotNetVersion => RuntimeInformation.FrameworkDescription;

    public string OperatingSystem => RuntimeInformation.OSDescription;

    public string Architecture => RuntimeInformation.ProcessArchitecture.ToString();

    public bool IsElevated { get; } = AdminElevation.IsElevated;

    public string ElevationCaption => IsElevated
        ? Strings.About_Elevation_Admin
        : Strings.About_Elevation_User;

    public string PageTitle => Strings.Shell_Nav_About;

    public string PageDescription => Strings.About_PageDescription;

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
        ChangelogStatus = HasChangelog ? string.Empty : Strings.About_Changelog_None;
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
            var payload = _errorReports.Build(null, Strings.About_Report_Subject);
            var copied = _clipboard.TrySetText(payload.LogClipboard);

            if (!_shell.Open(payload.IssueUrl))
            {
                _notifier.Notify(Strings.About_Report_BrowserFailed, StatusSeverity.Warning);
                return;
            }

            _notifier.Notify(
                copied
                    ? Strings.About_Report_Copied
                    : Strings.About_Report_CopyFailed,
                copied ? StatusSeverity.Info : StatusSeverity.Warning);
        }
        catch (Exception ex)
        {
            _logger.ReportFormFailed(ex);
            _notifier.Notify(Strings.About_Report_PrepFailed, StatusSeverity.Error);
        }
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        var text = new StringBuilder()
            .AppendLine($"{AppName} {Version}")
            .AppendLine(Strings.Format_About_Copy_Build(BuildInfoTooltip))
            .AppendLine($".NET: {DotNetVersion}")
            .AppendLine(Strings.Format_About_Copy_OS(OperatingSystem))
            .AppendLine(Strings.Format_About_Copy_Arch(Architecture))
            .Append(Strings.Format_About_Copy_Rights((IsElevated ? Strings.Shell_Elevation_Admin : Strings.Shell_Elevation_User)))
            .ToString();

        if (_clipboard.TrySetText(text))
        {
            _notifier.Notify(Strings.About_Copy_Success, StatusSeverity.Success);
            return;
        }

        _notifier.Notify(Strings.About_Copy_Failed, StatusSeverity.Warning);
    }

    private async Task FetchChangelogAsync()
    {
        try
        {
            IsChangelogLoading = true;
            ChangelogStatus = Strings.About_Changelog_Loading;

            var entries = await _coordinator.LoadChangelogAsync(CancellationToken.None).ConfigureAwait(true);

            ChangelogEntries = entries;
            ChangelogStatus = HasChangelog ? string.Empty : Strings.About_Changelog_None;
        }
        catch (UpdateException ex) when (ex.IsRateLimited)
        {
            ChangelogStatus = Strings.About_Changelog_RateLimited;
            _logger.UpdateChangelogFailed(ex);
        }
        catch (Exception ex)
        {
            ChangelogStatus = Strings.About_Changelog_Failed;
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
