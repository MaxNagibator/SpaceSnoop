using MahApps.Metro.IconPacks;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

public sealed partial class CleanupPageViewModel : ObservableObject, IPageHeader, IPageRefresh, IPageStatus
{
    private readonly IUiDispatcher _dispatcher;
    private readonly IUiTimer _activityTimer;
    private readonly Stopwatch _activityWatch = new();

    [ObservableProperty]
    private int _selectedSectionIndex;

    [ObservableProperty]
    private string _elapsedText = string.Empty;

    public CleanupViewModel Windows { get; }

    public DockerViewModel Docker { get; }

    public DeveloperCleanupViewModel Development { get; }

    [ObservableProperty]
    private IReadOnlyList<SegmentOption> _sections = BuildSections();

    public bool IsDockerActive
    {
        get => SelectedSectionIndex == 1;
        set
        {
            if (value || IsDockerActive)
            {
                SelectedSectionIndex = value ? 1 : 0;
            }
        }
    }

    public bool IsWindowsActive => SelectedSectionIndex == 0;

    public bool IsDevelopmentActive => SelectedSectionIndex == 2;

    public IReadOnlyList<IPageStatus> Operations { get; }

    public string PageTitle => LocalizationSource.Instance.Get("Cleanup.PageTitle");

    public string PageDescription => ActiveHeader.PageDescription;

    public string? RefreshTooltip => ActiveRefresh.RefreshTooltip;

    public string? StatusCaption => OperationStatus.StatusCaption;

    public bool IsBusy => OperationStatus.IsBusy;

    public bool IsIndeterminate => OperationStatus.IsIndeterminate;

    public double ProgressValue => OperationStatus.ProgressValue;

    public double ProgressMax => OperationStatus.ProgressMax;

    public ICommand? CancelCommand => OperationStatus.CancelCommand;

    private IPageStatus OperationStatus => ActiveStatus.IsBusy ? ActiveStatus
        : Operations.FirstOrDefault(operation => operation.IsBusy) ?? ActiveStatus;

    private IPageHeader ActiveHeader => SelectedSectionIndex switch { 1 => Docker, 2 => Development, _ => Windows };

    private IPageStatus ActiveStatus => SelectedSectionIndex switch { 1 => Docker, 2 => Development, _ => Windows };

    private IPageRefresh ActiveRefresh => SelectedSectionIndex switch { 1 => Docker, 2 => Development, _ => Windows };

    ICommand IPageRefresh.RefreshCommand => RefreshCommand;

    public CleanupPageViewModel(CleanupViewModel windows, DockerViewModel docker, DeveloperCleanupViewModel development, IUiDispatcher dispatcher)
    {
        Windows = windows;
        Docker = docker;
        Development = development;
        Operations = [Windows, Docker, Development];
        _dispatcher = dispatcher;
        _activityTimer = dispatcher.CreateTimer(TimeSpan.FromSeconds(1), UpdateElapsed);

        Windows.PropertyChanged += OnSectionChanged;
        Docker.PropertyChanged += OnSectionChanged;
        Development.PropertyChanged += OnSectionChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
    }

    private void OnLanguageChanged()
    {
        var sectionIndex = SelectedSectionIndex;
        Sections = BuildSections();
        if (sectionIndex >= 0 && sectionIndex < Sections.Count)
        {
            SelectedSectionIndex = sectionIndex;
        }

        OnPropertyChanged(nameof(SelectedSectionIndex));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        OnPropertyChanged(nameof(RefreshTooltip));
        if (_activityWatch.IsRunning || ElapsedText.Length > 0)
        {
            UpdateElapsed();
        }
    }

    private static IReadOnlyList<SegmentOption> BuildSections()
    {
        return
        [
            new(PackIconLucideKind.Trash2, LocalizationSource.Instance.Get("Cleanup.Section.Windows"), LocalizationSource.Instance.Get("Cleanup.Section.WindowsTip")),
            new(PackIconLucideKind.Container, LocalizationSource.Instance.Get("Cleanup.Section.Docker"), LocalizationSource.Instance.Get("Cleanup.Section.DockerTip")),
            new(PackIconLucideKind.Wrench, LocalizationSource.Instance.Get("Cleanup.Section.Dev"), LocalizationSource.Instance.Get("Cleanup.Section.DevTip")),
        ];
    }

    public async Task EnsureLoadedAsync()
    {
        if (IsDevelopmentActive)
        {
            await Development.EnsureLoadedAsync();
            return;
        }

        if (IsDockerActive)
        {
            await Docker.EnsureLoadedAsync();
            return;
        }

        await Windows.EnsureLoadedAsync();
    }

    public void ActivateDocker()
    {
        IsDockerActive = true;
    }

    async partial void OnSelectedSectionIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsWindowsActive));
        OnPropertyChanged(nameof(IsDockerActive));
        OnPropertyChanged(nameof(IsDevelopmentActive));
        NotifyProxied();

        await EnsureLoadedAsync();
    }

    private void OnSectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (IsBusy && !_activityWatch.IsRunning)
        {
            _activityWatch.Restart();
            UpdateElapsed();
            _activityTimer.Start();
        }
        else if (!IsBusy && _activityWatch.IsRunning)
        {
            _activityWatch.Stop();
            _activityTimer.Stop();
        }

        NotifyProxied();
    }

    private void UpdateElapsed()
    {
        ElapsedText = LocalizationSource.Instance.Format("Cleanup.ElapsedText", _activityWatch.Elapsed.ToString(@"hh\:mm\:ss"));
    }

    private void NotifyProxied()
    {
        _dispatcher.Invoke(() =>
        {
            OnPropertyChanged(nameof(PageDescription));
            OnPropertyChanged(nameof(RefreshTooltip));
            OnPropertyChanged(nameof(StatusCaption));
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsIndeterminate));
            OnPropertyChanged(nameof(ProgressValue));
            OnPropertyChanged(nameof(ProgressMax));
            OnPropertyChanged(nameof(CancelCommand));
            RefreshCommand.NotifyCanExecuteChanged();
        });
    }

    private bool CanRefresh()
    {
        return !ActiveStatus.IsBusy && ActiveRefresh.RefreshCommand.CanExecute(null);
    }

    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private Task RefreshAsync()
    {
        return ((IAsyncRelayCommand)ActiveRefresh.RefreshCommand).ExecuteAsync(null);
    }
}
