using KeepShell.Services;
using KeepShell.Updates;
using System.Runtime.InteropServices;
using System.Text;

namespace SpaceSnoop.Wpf.ViewModels.About;

public sealed partial class AboutViewModel : ObservableObject, IPageHeader, IDisposable
{
    private static BuildBadge CreateBadge() => BuildBadge.Build(
        BuildStamp.Read(Environment.ProcessPath, AppInfo.InformationalVersion),
        AppInfo.InformationalVersion,
        AppStorage.PortableDirectory,
        LocalizationSource.Instance.Get("About.BuildBadgeMissing"));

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
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
        SyncChangelogFromCoordinator();
    }

    public string AppName => AppInfo.Name;

    public string Version => AppInfo.Version;

    public string BuildInfo => CreateBadge().Value;

    public string BuildInfoTooltip => CreateBadge().Tooltip;

    public string RepoSlug => _repositoryProvider.Slug;

    public string Tagline => LocalizationSource.Instance.Get("About.Tagline");

    public string DotNetVersion => RuntimeInformation.FrameworkDescription;

    public string OperatingSystem => RuntimeInformation.OSDescription;

    public string Architecture => RuntimeInformation.ProcessArchitecture.ToString();

    public bool IsElevated { get; } = AdminElevation.IsElevated;

    public string ElevationCaption => LocalizationSource.Instance.Get(
        IsElevated ? "About.Elevation.Admin" : "About.Elevation.User");

    public string PageTitle => LocalizationSource.Instance.Get("About.PageTitle");

    public string PageDescription => LocalizationSource.Instance.Get("About.PageDescription");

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
        ChangelogStatus = HasChangelog ? string.Empty : LocalizationSource.Instance.Get("About.Changelog.None");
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
            var payload = _errorReports.Build(null, LocalizationSource.Instance.Get("About.Report.Subject"));
            var copied = _clipboard.TrySetText(payload.LogClipboard);

            if (!_shell.Open(payload.IssueUrl))
            {
                _notifier.Notify(LocalizationSource.Instance.Get("About.Report.BrowserFailed"), StatusSeverity.Warning);
                return;
            }

            _notifier.Notify(
                LocalizationSource.Instance.Get(copied ? "About.Report.Copied" : "About.Report.CopyFailed"),
                copied ? StatusSeverity.Info : StatusSeverity.Warning);
        }
        catch (Exception ex)
        {
            _logger.ReportFormFailed(ex);
            _notifier.Notify(LocalizationSource.Instance.Get("About.Report.PrepFailed"), StatusSeverity.Error);
        }
    }

    [RelayCommand]
    private void CopyDiagnostics()
    {
        var rights = LocalizationSource.Instance.Get(IsElevated ? "Shell.Elevation.Admin" : "Shell.Elevation.User");
        var text = new StringBuilder()
            .AppendLine($"{AppName} {Version}")
            .AppendLine(LocalizationSource.Instance.Format("About.Copy.Build", BuildInfoTooltip))
            .AppendLine($".NET: {DotNetVersion}")
            .AppendLine(LocalizationSource.Instance.Format("About.Copy.OS", OperatingSystem))
            .AppendLine(LocalizationSource.Instance.Format("About.Copy.Arch", Architecture))
            .Append(LocalizationSource.Instance.Format("About.Copy.Rights", rights))
            .ToString();

        if (_clipboard.TrySetText(text))
        {
            _notifier.Notify(LocalizationSource.Instance.Get("About.Copy.Success"), StatusSeverity.Success);
            return;
        }

        _notifier.Notify(LocalizationSource.Instance.Get("About.Copy.Failed"), StatusSeverity.Warning);
    }

    private async Task FetchChangelogAsync()
    {
        try
        {
            IsChangelogLoading = true;
            ChangelogStatus = LocalizationSource.Instance.Get("About.Changelog.Loading");

            var entries = await _coordinator.LoadChangelogAsync(CancellationToken.None).ConfigureAwait(true);

            ChangelogEntries = entries;
            ChangelogStatus = HasChangelog ? string.Empty : LocalizationSource.Instance.Get("About.Changelog.None");
        }
        catch (UpdateException ex) when (ex.IsRateLimited)
        {
            ChangelogStatus = LocalizationSource.Instance.Get("About.Changelog.RateLimited");
            _logger.UpdateChangelogFailed(ex);
        }
        catch (Exception ex)
        {
            ChangelogStatus = LocalizationSource.Instance.Get("About.Changelog.Failed");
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

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(BuildInfo));
        OnPropertyChanged(nameof(BuildInfoTooltip));
        OnPropertyChanged(nameof(Tagline));
        OnPropertyChanged(nameof(ElevationCaption));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
    }
}
