using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

public sealed class SyncLedgerViewModel : ObservableObject
{
    private readonly SyncGitViewModel _git;
    private readonly Func<SyncDirection> _direction;

    private ComparisonResult? _result;
    private bool _hashesCompared;
    private Dictionary<ComparisonStatus, int> _stats = SyncPlanNarrative.NewZeroStats();
    private Dictionary<ComparisonStatus, int> _dirStats = SyncPlanNarrative.NewZeroStats();
    private FreshnessSummary _freshness;
    private PlannedActions _plan = PlannedActions.Empty;
    private SyncPlanFreshnessState _planState = new(SyncPlanFreshness.Fresh);
    private (long? Left, long? Right) _free;
    private int _freeVersion;
    private bool _permanentNetwork;

    public bool HasResult => _result is not null;

    public bool SyncIsPrimary => HasActionableChanges();

    public int IdenticalCount => _stats[ComparisonStatus.Identical];

    public int LeftOnlyCount => _stats[ComparisonStatus.LeftOnly];

    public int RightOnlyCount => _stats[ComparisonStatus.RightOnly];

    public int ModifiedCount => _stats[ComparisonStatus.Modified];

    public int ConflictCount => _stats[ComparisonStatus.Conflict];

    public int IdenticalDirCount => _dirStats[ComparisonStatus.Identical];

    public int LeftOnlyDirCount => _dirStats[ComparisonStatus.LeftOnly];

    public int RightOnlyDirCount => _dirStats[ComparisonStatus.RightOnly];

    public int ModifiedDirCount => _dirStats[ComparisonStatus.Modified];

    public int DifferingTotal => LeftOnlyCount + RightOnlyCount + ModifiedCount + ConflictCount;

    public bool HasDifferences => DifferingTotal > 0;

    public double LeftOnlyFraction => Fraction(ComparisonStatus.LeftOnly);

    public double RightOnlyFraction => Fraction(ComparisonStatus.RightOnly);

    public double ModifiedFraction => Fraction(ComparisonStatus.Modified);

    public double ConflictFraction => Fraction(ComparisonStatus.Conflict);

    public bool SyncIsDestructive => (_plan.Deletes + _plan.DirDeletes) > 0;

    public string CompareCommandHint => LocalizationSource.Instance.Get(
        HasResult ? "Sync.Ledger.CompareAgainHint" : "Sync.Ledger.CompareFirstHint");

    public string SyncCommandHint => BuildSyncCommandHint();

    public bool HasPlanVolume => _plan.CopyBytes > 0 || _plan.DeleteBytes > 0;

    public bool HasPlanCopy => _plan.CopyBytes > 0;

    public bool HasPlanTrash => _plan.DeleteBytes > 0;

    public string PlanCopyText => SizeFormatter.Format(_plan.CopyBytes);

    public string PlanTrashText => SizeFormatter.Format(_plan.DeleteBytes);

    public string PlanVolumeHint => ConfirmDialogViewModel.AsText(
        SyncPlanNarrative.BuildPlanLines(
            _plan,
            null,
            SyncPlanNarrative.BuildReceivers(_result, _plan, _free),
            permanentNetwork: _result is not null && _permanentNetwork));

    public bool HasConflicts => ConflictCount > 0;

    public bool ShowNewerBadge => _result is not null && EffectiveNewerSide != NewerSide.None;

    public PackIconLucideKind NewerBadgeIconKind => EffectiveNewerSide switch
    {
        NewerSide.Left => PackIconLucideKind.ArrowLeft,
        NewerSide.Right => PackIconLucideKind.ArrowRight,
        _ => PackIconLucideKind.ArrowRightLeft,
    };

    public bool NewerIsLeft => EffectiveNewerSide == NewerSide.Left;

    public bool NewerIsRight => EffectiveNewerSide == NewerSide.Right;

    public string NewerBadgeText => EffectiveNewerSide switch
    {
        NewerSide.Left => LocalizationSource.Instance.Get("Overview.Row.NewerLeft"),
        NewerSide.Right => LocalizationSource.Instance.Get("Overview.Row.NewerRight"),
        NewerSide.Tie => LocalizationSource.Instance.Get("Overview.Row.NewerTie"),
        _ => string.Empty,
    };

    public string NewerBadgeTooltip => GitDecidesNewer
        ? LocalizationSource.Instance.Format(
            "Sync.Ledger.NewerGitTooltip",
            SyncGitViewModel.FormatStamp(_git.LeftState?.CommittedAt?.LocalDateTime),
            SyncGitViewModel.FormatStamp(_git.RightState?.CommittedAt?.LocalDateTime))
        : LocalizationSource.Instance.Format(
            "Sync.Ledger.NewerFilesTooltip",
            SyncGitViewModel.FormatStamp(_freshness.LeftChangedMax),
            SyncGitViewModel.FormatStamp(_freshness.RightChangedMax),
            Environment.NewLine,
            _freshness.LeftNewer.ToString("N0"),
            _freshness.RightNewer.ToString("N0"));

    public string CompositionHint => LocalizationSource.Instance.Format(
        "Sync.Ledger.CompositionHint",
        DifferingTotal.ToString("N0"),
        LeftOnlyCount.ToString("N0"),
        RightOnlyCount.ToString("N0"),
        ModifiedCount.ToString("N0"),
        ConflictCount.ToString("N0"),
        Environment.NewLine,
        LeftOnlyDirCount.ToString("N0"),
        RightOnlyDirCount.ToString("N0"),
        ModifiedDirCount.ToString("N0"),
        IdenticalDirCount.ToString("N0"),
        IdenticalCount.ToString("N0"));

    internal int Total { get; private set; }

    internal PlannedActions CurrentPlan => _result?.CountPlannedActions() ?? PlannedActions.Empty;

    private NewerSide EffectiveNewerSide => SyncPlanNarrative.CombineNewer(_freshness.Verdict, _git.GitInSync, _git.GitNewerSign);

    private bool GitDecidesNewer => _git.GitInSync || _git.GitNewerSign != 0;

    internal SyncLedgerViewModel(SyncGitViewModel git, Func<SyncDirection> direction)
    {
        _git = git;
        _direction = direction;
        _git.StateChanged += NotifyNewerBadgeChanged;
    }

    internal bool HasActionableChanges()
    {
        return _planState.IsExecutable && _result is not null && _result.CountPlannedActions().Total > 0;
    }

    internal void SetPlanState(SyncPlanFreshnessState state)
    {
        _planState = state;
        OnPropertyChanged(nameof(SyncIsPrimary));
        OnPropertyChanged(nameof(SyncCommandHint));
    }

    internal void Update(ComparisonResult? result, bool hashesCompared)
    {
        _result = result;
        _hashesCompared = hashesCompared;
        _free = default;
        _freeVersion++;

        if (result is null)
        {
            _stats = SyncPlanNarrative.NewZeroStats();
            _dirStats = SyncPlanNarrative.NewZeroStats();
            _freshness = default;
            _plan = PlannedActions.Empty;
            _permanentNetwork = false;
            Total = 0;
        }
        else
        {
            var stats = result.GetStatistics();

            _stats = stats;
            _dirStats = result.GetDirectoryStatistics();
            _freshness = SyncFreshness.Compute(result.Root);
            _plan = result.CountPlannedActions();
            _permanentNetwork = SyncPlanNarrative.HasUncDeleteOrOverwrite(result, false);
            Total = stats.Values.Sum();
            RefreshFreeSpace(result, _plan);
        }

        NotifyLedgerChanged();
    }

    internal void RefreshAfterSync(IReadOnlyDictionary<object, SyncOutcome> outcomes)
    {
        if (_result is null)
        {
            return;
        }

        var (files, dirs) = SyncPlanNarrative.CountRemaining(_result.Root, outcomes);
        _stats = files;
        _dirStats = dirs;
        Total = files.Values.Sum();
        _freshness = default;
        _plan = PlannedActions.Empty;
        _free = default;
        _freeVersion++;
        _permanentNetwork = false;
        NotifyLedgerChanged();
    }

    internal async Task<(ConfirmDialogViewModel Dialog, bool WarnsPermanentNetworkDelete)?> BuildSyncConfirmationAsync(
        ComparisonResult current,
        ConfirmChoice hashes,
        bool recycleOverwritten = true)
    {
        var before = current.CountPlannedActions();
        var freeTask = ReadFreeAsync(current, before);
        var permanentNetworkTask = Task.Run(() => SyncPlanNarrative.HasNetworkDeleteOrOverwrite(current, recycleOverwritten));
        await Task.WhenAll(freeTask, permanentNetworkTask);

        var free = freeTask.Result;
        var permanentNetwork = permanentNetworkTask.Result;
        var planned = current.CountPlannedActions();

        if (!ReferenceEquals(_result, current) || planned != before)
        {
            return null;
        }

        var direction = _direction();
        var deletes = planned.Deletes + planned.DirDeletes;
        var offerHashes = planned.ModifiedCopies > 0 && !_hashesCompared;
        var lines = SyncPlanNarrative.BuildPlanLines(
            planned,
            null,
            SyncPlanNarrative.BuildReceivers(current, planned, free),
            direction.BothWays,
            permanentNetwork);

        if (offerHashes)
        {
            lines.Add(new ConfirmGapLine());
            lines.Add(
                new ConfirmTextLine(
                    LocalizationSource.Instance.Get("Sync.Ledger.HashesHint"),
                    ConfirmTextTone.Muted));
        }

        var choices = new List<ConfirmChoice>
        {
            new(LocalizationSource.Instance.Get("Sync.Ledger.Cancel"), ConfirmChoiceKind.Dismissive),
        };

        if (offerHashes)
        {
            choices.Add(hashes);
        }

        choices.Add(new(LocalizationSource.Instance.Get("Sync.Ledger.Sync"), deletes > 0 ? ConfirmChoiceKind.Destructive : ConfirmChoiceKind.Primary));

        var dialog = new ConfirmDialogViewModel(LocalizationSource.Instance.Format("Sync.Ledger.DialogTitle", direction.Text), direction.IconKind, lines, choices)
        {
            Summary = SyncPlanNarrative.DescribePlanVolume(planned, permanentNetwork),
            Warning = BuildSyncWarning(current, deletes, permanentNetwork),
        };

        return (dialog, permanentNetwork);
    }

    private void RefreshFreeSpace(ComparisonResult result, PlannedActions plan)
    {
        var version = ++_freeVersion;
        var scheduler = SynchronizationContext.Current is null ? TaskScheduler.Default : TaskScheduler.FromCurrentSynchronizationContext();

        _ = ReadFreeAsync(result, plan)
            .ContinueWith(
                read =>
                {
                    if (version != _freeVersion)
                    {
                        return;
                    }

                    _free = read.Result;
                    OnPropertyChanged(nameof(PlanVolumeHint));
                    OnPropertyChanged(nameof(SyncCommandHint));
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                scheduler);

        _ = Task.Run(() => SyncPlanNarrative.HasNetworkDeleteOrOverwrite(result, false))
            .ContinueWith(
                network =>
                {
                    if (version != _freeVersion)
                    {
                        return;
                    }

                    _permanentNetwork = network.Result;
                    OnPropertyChanged(nameof(PlanVolumeHint));
                    OnPropertyChanged(nameof(SyncCommandHint));
                },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                scheduler);
    }

    private static async Task<(long? Left, long? Right)> ReadFreeAsync(ComparisonResult result, PlannedActions plan)
    {
        var left = plan.RequiredLeftBytes > 0 ? VolumeSpace.ReadFreeAsync(result.LeftPath) : Task.FromResult<long?>(null);
        var right = plan.RequiredRightBytes > 0 ? VolumeSpace.ReadFreeAsync(result.RightPath) : Task.FromResult<long?>(null);

        return (await left, await right);
    }

    private static string? BuildSyncWarning(ComparisonResult current, int deletes, bool permanentNetwork)
    {
        var incomplete = SyncPlanNarrative.DescribeIncomplete(current);
        var links = current.SkippedLinks() is { Count: > 0 } skipped ? SyncPlanNarrative.DescribeSkippedLinks(skipped) : null;
        var recency = deletes > 0 ? SyncPlanNarrative.DescribeDeletionRecency(current) : null;
        var network = permanentNetwork ? SyncPlanNarrative.NetworkDeleteWarning : null;

        return string.Join(
            ' ',
            new[]
            {
                network, incomplete, links, recency,
            }.OfType<string>()) is { Length: > 0 } warning
            ? warning
            : null;
    }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(CompareCommandHint));
        OnPropertyChanged(nameof(SyncCommandHint));
        OnPropertyChanged(nameof(PlanVolumeHint));
        OnPropertyChanged(nameof(NewerBadgeText));
        OnPropertyChanged(nameof(NewerBadgeTooltip));
        OnPropertyChanged(nameof(CompositionHint));
    }

    private string BuildSyncCommandHint()
    {
        if (_result is null)
        {
            return LocalizationSource.Instance.Get("Sync.Ledger.CompareFirst");
        }

        if (_planState.RefusalMessage is { } refusal)
        {
            return refusal;
        }

        var direction = _direction();
        var permanentNetwork = _permanentNetwork;
        var lines = SyncPlanNarrative.BuildPlanLines(_plan, direction.Text, SyncPlanNarrative.BuildReceivers(_result, _plan, _free), direction.BothWays, permanentNetwork);

        if (SyncIsDestructive)
        {
            lines.Add(new ConfirmGapLine());
            lines.Add(new ConfirmTextLine(
                LocalizationSource.Instance.Get(permanentNetwork ? "Sync.Ledger.PermOverwrites" : "Sync.Ledger.BinOverwrites")));
        }

        return ConfirmDialogViewModel.AsText(lines);
    }

    private double Fraction(ComparisonStatus status)
    {
        var differing = DifferingTotal;

        return differing > 0 ? (double)_stats[status] / differing : 0;
    }

    private void NotifyLedgerChanged()
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(IdenticalCount));
        OnPropertyChanged(nameof(LeftOnlyCount));
        OnPropertyChanged(nameof(RightOnlyCount));
        OnPropertyChanged(nameof(ModifiedCount));
        OnPropertyChanged(nameof(ConflictCount));
        OnPropertyChanged(nameof(IdenticalDirCount));
        OnPropertyChanged(nameof(LeftOnlyDirCount));
        OnPropertyChanged(nameof(RightOnlyDirCount));
        OnPropertyChanged(nameof(ModifiedDirCount));
        OnPropertyChanged(nameof(DifferingTotal));
        OnPropertyChanged(nameof(HasDifferences));
        OnPropertyChanged(nameof(LeftOnlyFraction));
        OnPropertyChanged(nameof(RightOnlyFraction));
        OnPropertyChanged(nameof(ModifiedFraction));
        OnPropertyChanged(nameof(ConflictFraction));
        OnPropertyChanged(nameof(HasConflicts));
        OnPropertyChanged(nameof(CompositionHint));
        OnPropertyChanged(nameof(SyncIsDestructive));
        OnPropertyChanged(nameof(CompareCommandHint));
        OnPropertyChanged(nameof(SyncCommandHint));
        OnPropertyChanged(nameof(HasPlanVolume));
        OnPropertyChanged(nameof(HasPlanCopy));
        OnPropertyChanged(nameof(HasPlanTrash));
        OnPropertyChanged(nameof(PlanCopyText));
        OnPropertyChanged(nameof(PlanTrashText));
        OnPropertyChanged(nameof(PlanVolumeHint));
        NotifyNewerBadgeChanged();
        OnPropertyChanged(nameof(SyncIsPrimary));
    }

    private void NotifyNewerBadgeChanged()
    {
        OnPropertyChanged(nameof(ShowNewerBadge));
        OnPropertyChanged(nameof(NewerBadgeIconKind));
        OnPropertyChanged(nameof(NewerBadgeText));
        OnPropertyChanged(nameof(NewerBadgeTooltip));
        OnPropertyChanged(nameof(NewerIsLeft));
        OnPropertyChanged(nameof(NewerIsRight));
    }
}
