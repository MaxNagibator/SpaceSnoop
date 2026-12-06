using KeepShell.Services;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Schedule;

public sealed partial class ScheduleBulkViewModel : ObservableObject
{
    private readonly ScheduleViewModel _owner;
    private readonly IDialogService _dialogs;
    private readonly ILogger _logger;

    [ObservableProperty]
    private int _modeIndex = -1;

    [ObservableProperty]
    private int _winnerIndex = -1;

    private int _intervalIndex = -1;

    [ObservableProperty]
    private string _time = "03:00";

    [ObservableProperty]
    private string _exclusions = string.Empty;

    [ObservableProperty]
    private string _message = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelRunCommand))]
    [NotifyCanExecuteChangedFor(nameof(EnableCommand))]
    [NotifyCanExecuteChangedFor(nameof(DisableCommand))]
    [NotifyCanExecuteChangedFor(nameof(ApplyScheduleCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private bool _isRunning;

    private CancellationTokenSource? _cts;

    public IReadOnlyList<SegmentOption> Modes => _owner.Modes;

    public IReadOnlyList<SegmentOption> Winners => _owner.Winners;

    public IReadOnlyList<string> Intervals => _owner.Intervals;

    public IReadOnlyList<SegmentOption> IntervalOptions => _owner.IntervalOptions;

    public int IntervalIndex
    {
        get => _intervalIndex;
        set
        {
            if (value < 0)
            {
                OnPropertyChanged();
                return;
            }

            SetProperty(ref _intervalIndex, value);
        }
    }

    public int SelectedCount => _owner.Profiles.Count(profile => profile.IsSelected);

    public bool HasSelection => SelectedCount > 0;

    public string SelectionSummary => LocalizationSource.Instance.Format("Schedule.Bulk.SelectionSummary", SelectedCount, _owner.Profiles.Count);

    internal ScheduleBulkViewModel(ScheduleViewModel owner, IDialogService dialogs, ILogger logger)
    {
        _owner = owner;
        _dialogs = dialogs;
        _logger = logger;
    }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(SelectionSummary));
    }

    public void NotifySelectionChanged()
    {
        OnPropertyChanged(nameof(SelectedCount));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectionSummary));

        ModeIndex = -1;
        WinnerIndex = -1;
        _intervalIndex = -1;
        OnPropertyChanged(nameof(IntervalIndex));
        Message = string.Empty;
    }

    partial void OnModeIndexChanged(int value)
    {
        if (value < 0)
        {
            return;
        }

        if (!ConfirmDirectionChange(value))
        {
            ModeIndex = -1;
            return;
        }

        ApplyToSelected(profile => profile.SelectedModeIndex = value, LocalizationSource.Instance.Format("Schedule.Bulk.WhatMode", SyncOptions.Modes[value].Text));
    }

    partial void OnWinnerIndexChanged(int value)
    {
        if (value < 0)
        {
            return;
        }

        ApplyToSelected(profile => profile.SelectedWinnerIndex = value, LocalizationSource.Instance.Format("Schedule.Bulk.WhatWinner", SyncOptions.Winners[value].Text));
    }

    [RelayCommand]
    private void SelectAll()
    {
        SetSelection(true);
    }

    [RelayCommand]
    private void ClearSelection()
    {
        SetSelection(false);
    }

    [RelayCommand]
    private void MirrorOn()
    {
        SetMirror(true);
    }

    [RelayCommand]
    private void MirrorOff()
    {
        SetMirror(false);
    }

    private bool CanRun()
    {
        return !IsRunning;
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task EnableAsync()
    {
        return SetEnabledAsync(true);
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task DisableAsync()
    {
        return SetEnabledAsync(false);
    }

    private bool CanCancelRun()
    {
        return IsRunning;
    }

    [RelayCommand(CanExecute = nameof(CanCancelRun))]
    private void CancelRun()
    {
        _cts?.Cancel();
    }

    [RelayCommand]
    private void ApplyExclusions()
    {
        var value = Exclusions.Trim();

        ApplyToSelected(
            profile => profile.Exclusions = value,
            value.Length == 0
                ? LocalizationSource.Instance.Get("Schedule.Bulk.ExclusionsCleared")
                : LocalizationSource.Instance.Format("Schedule.Bulk.WhatExclusions", value));
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task ApplyScheduleAsync()
    {
        if (IntervalIndex < 0)
        {
            Message = LocalizationSource.Instance.Get("Schedule.Bulk.PickInterval");
            return;
        }

        var interval = IntervalIndex;
        var time = Time.Trim();
        var timeApplicable = interval != 2;

        if (timeApplicable && !SyncProfile.IsValidTime(time))
        {
            Message = LocalizationSource.Instance.Get("Sync.Profile.InvalidTime");
            return;
        }

        var targets = SelectedProfiles();

        var changed = ApplyTo(
            targets,
            profile =>
            {
                profile.SelectedIntervalIndex = interval;

                if (timeApplicable)
                {
                    profile.Time = time;
                }
            },
            LocalizationSource.Instance.Format("Schedule.Bulk.WhatSchedule", Intervals[interval]));

        if (!changed)
        {
            return;
        }

        var scheduled = Array.FindAll(targets, profile => profile.Enabled);
        var run = await RewriteTasksAsync(scheduled);

        if (run.Cancelled)
        {
            Message += LocalizationSource.Instance.Format("Schedule.Bulk.TasksRewrittenPartial", run.Applied, scheduled.Length);
        }
    }

    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task DeleteAsync()
    {
        var targets = SelectedProfiles();

        if (targets.Length == 0)
        {
            return;
        }

        var confirm = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("Schedule.Bulk.DeleteTitle"),
            PackIconLucideKind.Trash2,
            [
                new ConfirmMetricLine(LocalizationSource.Instance.Get("Schedule.Bulk.DeleteMetric"), $"{targets.Length:N0}", string.Empty, ConfirmMetricTone.Danger),
                new ConfirmTextLine(LocalizationSource.Instance.Get("Schedule.Bulk.DeleteNote1"), ConfirmTextTone.Muted),
                new ConfirmGapLine(),
                new ConfirmTextLine(LocalizationSource.Instance.Get("Schedule.Bulk.DeleteNote2")),
            ],
            [
                new(LocalizationSource.Instance.Get("Sync.Ledger.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Schedule.Bulk.DeleteConfirm"), ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = LocalizationSource.Instance.Get("Schedule.Bulk.DeleteWarning"),
        };

        if (!await _dialogs.ShowAsync(confirm))
        {
            return;
        }

        var detached = new List<SyncProfileViewModel>();

        var removed = await RunBatchAsync(
            targets,
            async profile =>
            {
                var taskName = profile.TaskName;
                await Task.Run(() => _owner.Scheduler.Remove(taskName), CancellationToken.None);
                detached.Add(profile);

                return true;
            });

        foreach (var profile in detached)
        {
            _owner.Profiles.Remove(profile);
        }

        _owner.Persist();

        Message = removed.Cancelled
            ? LocalizationSource.Instance.Format("Schedule.Bulk.DeletedPartial", removed.Applied, targets.Length)
            : string.Empty;

        _logger.ScheduleBulkRemoved(removed.Applied);
    }

    private SyncProfileViewModel[] SelectedProfiles()
    {
        return _owner.Profiles.Where(profile => profile.IsSelected).ToArray();
    }

    private void SetSelection(bool value)
    {
        foreach (var profile in _owner.Profiles)
        {
            profile.IsSelected = value;
        }
    }

    private bool ConfirmDirectionChange(int mode)
    {
        var mirrored = SelectedProfiles().Count(profile => profile.Mirror && profile.SelectedModeIndex != mode);

        if (mirrored == 0)
        {
            return true;
        }

        var side = LocalizationSource.Instance.Get(mode switch
        {
            1 => "Schedule.Bulk.SideLeft",
            2 => "Schedule.Bulk.SideLoser",
            _ => "Schedule.Bulk.SideRight",
        });

        return _dialogs.ConfirmWarning(
            LocalizationSource.Instance.Get("Schedule.Bulk.DirectionChangeTitle"),
            LocalizationSource.Instance.Format("Schedule.Bulk.DirectionChangeBody", mirrored, side));
    }

    private void SetMirror(bool value)
    {
        var selected = SelectedProfiles();
        var targets = Array.FindAll(selected, profile => profile.MirrorApplicable);
        var skipped = selected.Length - targets.Length;

        if (targets.Length == 0)
        {
            Message = LocalizationSource.Instance.Format("Schedule.Bulk.MirrorInapplicable", skipped);
            return;
        }

        ApplyTo(
            targets,
            profile => profile.Mirror = value,
            LocalizationSource.Instance.Get(value ? "Schedule.Bulk.MirrorOn" : "Schedule.Bulk.MirrorOff"));

        if (skipped > 0)
        {
            Message += LocalizationSource.Instance.Format("Schedule.Bulk.MirrorSkipped", skipped);
        }
    }

    private async Task SetEnabledAsync(bool value)
    {
        var targets = SelectedProfiles();

        if (targets.Length == 0)
        {
            return;
        }

        var rejected = 0;

        var run = await RunBatchAsync(
            targets,
            async profile =>
            {
                var attempt = profile.EnableAttempt;

                if (!await profile.ValidateEnableAsync(value))
                {
                    rejected++;
                    return false;
                }

                if (!_owner.Profiles.Contains(profile) || profile.EnableAttempt != attempt)
                {
                    return false;
                }

                var request = profile.BuildScheduleRequest(value);
                var outcome = await Task.Run(() => _owner.Scheduler.Apply(request), CancellationToken.None);

                if (outcome.Ok)
                {
                    profile.CommitEnabled(value);
                }

                profile.ApplyScheduleOutcome(outcome);

                return outcome.Ok;
            });

        _owner.Persist();

        var rest = rejected > 0 ? LocalizationSource.Instance.Get("Schedule.Bulk.RejectedSuffix") : string.Empty;
        var tail = run.Cancelled ? LocalizationSource.Instance.Get("Schedule.Bulk.CancelledSuffix") : string.Empty;

        Message = value
            ? LocalizationSource.Instance.Format("Schedule.Bulk.EnabledSummary", run.Applied, targets.Length, rest, tail)
            : LocalizationSource.Instance.Format("Schedule.Bulk.DisabledSummary", run.Applied, tail);

        _logger.ScheduleBulkApplied(LocalizationSource.Instance.Get(value ? "Schedule.Bulk.LogEnable" : "Schedule.Bulk.LogDisable"), run.Applied);
    }

    private Task<BatchRun> RewriteTasksAsync(SyncProfileViewModel[] targets)
    {
        return RunBatchAsync(
            targets,
            async profile =>
            {
                var request = profile.BuildScheduleRequest();
                var outcome = await Task.Run(() => _owner.Scheduler.Apply(request), CancellationToken.None);

                profile.ApplyScheduleOutcome(outcome);

                return outcome.Ok;
            });
    }

    private async Task<BatchRun> RunBatchAsync(SyncProfileViewModel[] targets, Func<SyncProfileViewModel, Task<bool>> step)
    {
        if (targets.Length == 0 || IsRunning)
        {
            return new(0, false);
        }

        _cts = new();
        var token = _cts.Token;
        IsRunning = true;

        var applied = 0;
        var cancelled = false;

        try
        {
            foreach (var profile in targets)
            {
                if (token.IsCancellationRequested)
                {
                    cancelled = true;
                    break;
                }

                if (await step(profile))
                {
                    applied++;
                }
            }
        }
        finally
        {
            IsRunning = false;
            _cts.Dispose();
            _cts = null;
        }

        return new(applied, cancelled);
    }

    private void ApplyToSelected(Action<SyncProfileViewModel> apply, string what)
    {
        ApplyTo(SelectedProfiles(), apply, what);
    }

    private bool ApplyTo(SyncProfileViewModel[] targets, Action<SyncProfileViewModel> apply, string what)
    {
        if (targets.Length == 0)
        {
            Message = LocalizationSource.Instance.Get("Schedule.Bulk.NoApplicable");
            return false;
        }

        foreach (var profile in targets)
        {
            apply(profile);
        }

        _owner.Persist();

        Message = LocalizationSource.Instance.Format("Schedule.Bulk.AppliedTo", targets.Length, what);
        _logger.ScheduleBulkApplied(what, targets.Length);

        return true;
    }

    private readonly record struct BatchRun(int Applied, bool Cancelled);
}
