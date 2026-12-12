using KeepShell.Services;
using MahApps.Metro.IconPacks;
using System.Collections.ObjectModel;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.ViewModels.Schedule;

public sealed partial class ScheduleViewModel : ObservableObject, IPageHeader, IPageRefresh
{
    private readonly IDialogService _dialogs;
    private readonly IUiDispatcher _uiDispatcher;
    private readonly ILogger<ScheduleViewModel> _logger;

    private bool _migrated;
    private bool _persisting;

    public ISettingsStore Settings { get; }

    public IFilePicker FilePicker { get; }

    public IShellLauncher Shell { get; }

    public IScheduleRunner Scheduler { get; }

    public ScheduleBulkViewModel Bulk { get; }

    public IReadOnlyList<SegmentOption> Modes => SyncOptions.Modes;

    public IReadOnlyList<SegmentOption> Winners => SyncOptions.Winners;

    public IReadOnlyList<string> Intervals { get; } = [Strings.Schedule_Interval_Daily, Strings.Schedule_Interval_Hourly, Strings.Schedule_Interval_AtLogon];

    public IReadOnlyList<SegmentOption> IntervalOptions { get; } =
    [
        new(PackIconLucideKind.Calendar, Strings.Schedule_Interval_Daily, Strings.Schedule_Interval_DailyTip),
        new(PackIconLucideKind.Clock, Strings.Schedule_Interval_Hourly, Strings.Schedule_Interval_HourlyTip),
        new(PackIconLucideKind.LogIn, Strings.Schedule_Interval_AtLogonShort, Strings.Schedule_Interval_AtLogonTip),
    ];

    public bool PathSuggest => Settings.GetBool(SettingsKeys.SyncPathSuggest, AppDefaults.SyncPathSuggestDefault);

    public ObservableCollection<SyncProfileViewModel> Profiles { get; } = [];

    public ObservableCollection<ScheduleRunEntry> History { get; } = [];

    public bool HasProfiles => Profiles.Count > 0;

    public bool HasHistory => History.Count > 0;

    public string PageTitle => Strings.Shell_Nav_Schedule;

    public string PageDescription =>
        Strings.Schedule_PageDescription;

    public string? RefreshTooltip => Strings.Schedule_RefreshTooltip;

    ICommand IPageRefresh.RefreshCommand => RefreshStatusesCommand;

    public ScheduleViewModel(
        ISettingsStore settings,
        IDialogService dialogs,
        IFilePicker filePicker,
        IShellLauncher shell,
        IScheduleRunner scheduler,
        IUiDispatcher uiDispatcher,
        ILogger<ScheduleViewModel> logger)
    {
        Settings = settings;
        _dialogs = dialogs;
        FilePicker = filePicker;
        Shell = shell;
        Scheduler = scheduler;
        _uiDispatcher = uiDispatcher;
        _logger = logger;

        Bulk = new(this, dialogs, logger);

        ReloadProfiles();

        Profiles.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HasProfiles));
            Bulk.NotifySelectionChanged();
        };

        Settings.Changed += OnSettingsChanged;
    }

    public void Refresh()
    {
        _ = RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        EnsureMigrated();

        var profiles = Profiles.ToArray();
        var statuses = await Task.Run(() => Array.ConvertAll(profiles, profile => SyncScheduler.Query(profile.TaskName)));

        for (var i = 0; i < profiles.Length; i++)
        {
            profiles[i].ApplyStatus(statuses[i]);
        }

        LoadHistory();
    }

    public void Persist()
    {
        _persisting = true;

        try
        {
            SyncProfileStore.Save(Settings, Profiles.Select(profile => profile.ToModel()));
        }
        finally
        {
            _persisting = false;
        }
    }

    public void RemoveProfile(SyncProfileViewModel profile)
    {
        Profiles.Remove(profile);
        Persist();
        _logger.ScheduleProfileRemoved(profile.DisplayName);
    }

    public void LogSaved(string name, bool enabled)
    {
        _logger.ScheduleProfileSaved(name, enabled);
    }

    public void LogRunNow(string name)
    {
        _logger.ScheduleProfileRunNow(name);
    }

    public void LogTaskFailed(string name, string error)
    {
        _logger.ScheduleTaskFailed(name, error);
    }

    private void OnSettingsChanged(object? sender, string key)
    {
        if (!_persisting && key == SettingsKeys.ScheduleProfiles)
        {
            ReloadProfiles();
        }
        else if (key == SettingsKeys.SyncPathSuggest)
        {
            OnPropertyChanged(nameof(PathSuggest));

            foreach (var profile in Profiles)
            {
                profile.NotifyPathSuggestChanged();
            }
        }
    }

    [RelayCommand]
    private void AddProfile()
    {
        var model = new SyncProfile
        {
            Id = Guid.NewGuid().ToString("N")[..8],
            Name = Strings.Format_Schedule_NewProfileName(Profiles.Count + 1),
            Left = (Settings.GetStringValue(SettingsKeys.SyncLeft) ?? string.Empty).Trim(),
            Right = (Settings.GetStringValue(SettingsKeys.SyncRight) ?? string.Empty).Trim(),
            Mode = Settings.GetInt(SettingsKeys.SyncMode),
            Mirror = Settings.GetBool(SettingsKeys.SyncMirror),
            Winner = SyncProfile.WinnerFromIndex(Settings.GetInt(SettingsKeys.SyncWinner)),
            Exclusions = (Settings.GetStringValue(SettingsKeys.SyncExclusions) ?? string.Empty).Trim(),
        };

        var profile = new SyncProfileViewModel(this, model)
        {
            IsEditing = true,
        };

        Profiles.Add(profile);
        Persist();
    }

    [RelayCommand]
    private async Task CreateBatch()
    {
        using var dialog = new BatchCreateProfilesDialogViewModel(Settings, FilePicker, _uiDispatcher, _logger);

        if (!await _dialogs.ShowAsync(dialog) || dialog.CreatedProfiles.Count == 0)
        {
            return;
        }

        foreach (var model in dialog.CreatedProfiles)
        {
            Profiles.Add(new(this, model));
        }

        Persist();
        _logger.ScheduleBatchCreated(dialog.CreatedProfiles.Count);
    }

    [RelayCommand]
    private Task RefreshStatuses()
    {
        return RefreshAsync();
    }

    private void EnsureMigrated()
    {
        if (_migrated)
        {
            return;
        }

        _migrated = true;

        if (Profiles.Count > 0 || ScheduleMigration.BuildLegacyProfile(Settings) is not { } model)
        {
            return;
        }

        Profiles.Add(new(this, model));
        Persist();

        if (!model.Enabled)
        {
            return;
        }

        ScheduleMigration.ReplaceLegacyTask(model);
        _logger.ScheduleProfileMigrated(model.Name);
    }

    private void LoadHistory()
    {
        History.Clear();

        var runs = SyncLog.ReadTail(
            AppStorage.DataDirectory,
            SyncLogOrigin.Scheduled,
            40,
            _logger);

        foreach (var run in runs)
        {
            var name = string.IsNullOrEmpty(run.Name) ? string.Empty : $" [{run.Name}]";
            var verify = SyncPlanNarrative.DescribeVerify(run.Verify, run.MismatchCount);
            var cancelled = run.Cancelled ? Strings.SyncLog_CancelledSuffix : string.Empty;
            var text = Strings.Format_SyncLog_Header(
                run.Timestamp, Strings.SyncLog_Origin_Scheduled, name,
                run.SuccessCount, run.ErrorCount, verify, cancelled);
            History.Add(new(text, run.HasErrors));
        }

        OnPropertyChanged(nameof(HasHistory));
    }

    private void ReloadProfiles()
    {
        Profiles.Clear();

        foreach (var model in SyncProfileStore.Load(Settings))
        {
            NetworkDiscovery.Remember(model.Left);
            NetworkDiscovery.Remember(model.Right);
            Profiles.Add(new(this, model));
        }

        OnPropertyChanged(nameof(HasProfiles));
    }
}

public sealed record ScheduleRunEntry(string Text, bool HasErrors);
