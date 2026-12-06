using KeepShell.Services;
using MahApps.Metro.IconPacks;
using SpaceSnoop.Core.Git;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

public sealed partial class SyncGitViewModel : ObservableObject
{
    private readonly ISettingsStore _settings;
    private readonly IDialogService _dialogs;
    private readonly ILogger _logger;
    private readonly GitService _git = new();

    private string? _leftPath;
    private string? _rightPath;
    private CancellationTokenSource? _read;
    private int _historyGeneration;
    private bool _gitHistoryLoaded;
    private bool _gitPromptDeclined;

    [ObservableProperty]
    private int _gitHistoryCount;

    public event Action? StateChanged;

    public static IReadOnlyList<GitHistoryCountOption> GitHistoryCountOptions => GitHistoryCountOption.All;

    public GitHistoryCountOption SelectedGitHistoryCountOption
    {
        get => GitHistoryCountOption.FromCount(GitHistoryCount);
        set
        {
            if (value is null)
            {
                OnPropertyChanged();
                return;
            }

            GitHistoryCount = value.Count;
        }
    }

    public bool HasGit => LeftState is not null || RightState is not null;

    public bool LeftIsRepo => LeftState is not null;

    public bool RightIsRepo => RightState is not null;

    public string LeftGitBranch => SyncGitText.FormatBranch(LeftState);

    public string RightGitBranch => SyncGitText.FormatBranch(RightState);

    public string LeftGitHead => SyncGitText.FormatHead(LeftState);

    public string RightGitHead => SyncGitText.FormatHead(RightState);

    public string LeftGitDirty => SyncGitText.FormatDirty(LeftState);

    public string RightGitDirty => SyncGitText.FormatDirty(RightState);

    public bool LeftGitIsDirty => LeftState?.IsDirty == true;

    public bool RightGitIsDirty => RightState?.IsDirty == true;

    public string LeftGitUpstream => SyncGitText.FormatUpstream(LeftState);

    public string RightGitUpstream => SyncGitText.FormatUpstream(RightState);

    public bool GitInSync =>
        LeftState is not null
        && RightState is not null
        && LeftState.HasCommits
        && RightState.HasCommits
        && string.Equals(LeftState.Oid, RightState.Oid, StringComparison.OrdinalIgnoreCase)
        && !LeftState.IsDirty
        && !RightState.IsDirty;

    public PackIconLucideKind GitVerdictIconKind
    {
        get
        {
            if (GitInSync)
            {
                return PackIconLucideKind.Check;
            }

            return GitNewerSign switch
            {
                < 0 => PackIconLucideKind.ArrowLeft,
                > 0 => PackIconLucideKind.ArrowRight,
                _ => PackIconLucideKind.GitCompareArrows,
            };
        }
    }

    public bool GitShowsNewer => GitNewerSign != 0;

    public string GitVerdictText
    {
        get
        {
            if (LeftState is null || RightState is null)
            {
                return LocalizationSource.Instance.Get("Sync.Git.OneNotRepo");
            }

            if (!LeftState.HasCommits || !RightState.HasCommits)
            {
                return SyncGitText.NoCommits;
            }

            if (!string.Equals(LeftState.Oid, RightState.Oid, StringComparison.OrdinalIgnoreCase))
            {
                var newer = DescribeNewer(LeftState.CommittedAt, RightState.CommittedAt);

                return newer.Length == 0
                    ? LocalizationSource.Instance.Get("Sync.Git.DifferentCommits")
                    : LocalizationSource.Instance.Format("Sync.Git.DifferentCommitsWithNewer", newer);
            }

            return LocalizationSource.Instance.Get(
                LeftState.IsDirty || RightState.IsDirty ? "Sync.Git.SameCommitDirty" : "Sync.Git.SameCommitClean");
        }
    }

    public IReadOnlyList<GitCommit> LeftGitLog { get; private set; } = [];

    public IReadOnlyList<GitCommit> RightGitLog { get; private set; } = [];

    public bool GitHistoryExpanded { get; private set; }

    public PackIconLucideKind GitHistoryIconKind => GitHistoryExpanded ? PackIconLucideKind.ChevronUp : PackIconLucideKind.ChevronDown;

    public bool LeftGitLogEmpty => _gitHistoryLoaded && LeftGitLog.Count == 0;

    public bool RightGitLogEmpty => _gitHistoryLoaded && RightGitLog.Count == 0;

    public string LeftGitLogEmptyText => LeftState is null ? LocalizationSource.Instance.Get("Sync.Git.NotRepo") : SyncGitText.NoCommits;

    public string RightGitLogEmptyText => RightState is null ? LocalizationSource.Instance.Get("Sync.Git.NotRepo") : SyncGitText.NoCommits;

    public string? GitTooltip
    {
        get
        {
            if (LeftState is not { HasCommits: true } left
                || RightState is not { HasCommits: true } right
                || string.Equals(left.Oid, right.Oid, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return LocalizationSource.Instance.Format(
                "Sync.Git.Tooltip",
                FormatStamp(left.CommittedAt?.LocalDateTime),
                FormatStamp(right.CommittedAt?.LocalDateTime),
                Environment.NewLine);
        }
    }

    internal GitRepoState? LeftState { get; private set; }

    internal GitRepoState? RightState { get; private set; }

    internal int GitNewerSign
    {
        get
        {
            if (LeftState is not { HasCommits: true } left
                || RightState is not { HasCommits: true } right
                || string.Equals(left.Oid, right.Oid, StringComparison.OrdinalIgnoreCase)
                || left.CommittedAt is not { } l
                || right.CommittedAt is not { } r
                || l == r)
            {
                return 0;
            }

            return l > r ? -1 : 1;
        }
    }

    public SyncGitViewModel(ISettingsStore settings, IDialogService dialogs, ILogger logger)
    {
        _settings = settings;
        _dialogs = dialogs;
        _logger = logger;
        _gitHistoryCount = settings.GetInt(SettingsKeys.SyncGitHistoryCount, AppDefaults.GitHistoryCountDefault);
    }

    // TODO: «новее» по дате коммита, не по предкам; ancestry-вердикт требует общего хранилища объектов (cross-repo merge-base)
    internal static string DescribeNewer(DateTimeOffset? left, DateTimeOffset? right)
    {
        if (left is not { } l || right is not { } r || l == r)
        {
            return string.Empty;
        }

        var side = LocalizationSource.Instance.Get(l > r ? "Sync.Git.LeftNewer" : "Sync.Git.RightNewer");

        return LocalizationSource.Instance.Format("Sync.Git.NewerBy", side, FormatAge((l - r).Duration()));
    }

    internal void RefreshLanguage() => NotifyChanged(notifyListeners: false);

    internal static string FormatStamp(DateTime? value) => value is { } stamp ? stamp.ToString("yyyy-MM-dd HH:mm") : "–";

    internal static string FormatAge(DateTime value)
    {
        var days = (int)(DateTime.Now.Date - value.Date).TotalDays;

        if (days <= 0)
        {
            return LocalizationSource.Instance.Get("Sync.Git.Today");
        }

        if (days == 1)
        {
            return LocalizationSource.Instance.Get("Sync.Git.Yesterday");
        }

        var word = LocalizationSource.Instance.PluralWord(days, "Sync.Git.DaysAgoPlural");
        return word.Contains("{0}", StringComparison.Ordinal)
            ? string.Format(CoreLoc.CurrentCulture, word, days.ToString("N0"))
            : $"{days:N0} {word}";
    }

    internal async Task ReadAsync(string left, string right, CancellationToken cancellationToken)
    {
        CancelRead();
        using var read = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _read = read;
        _leftPath = left;
        _rightPath = right;

        try
        {
            GitRepoState? leftGit;
            GitRepoState? rightGit;

            try
            {
                (leftGit, rightGit) = await Task.Run(
                    async () => (await _git.ReadAsync(left, read.Token), await _git.ReadAsync(right, read.Token)),
                    read.Token);
            }
            catch (Exception ex)
            {
                if (ReferenceEquals(_read, read))
                {
                    _logger.GitStateFailed(ex.Unwrap());
                    Clear();
                }

                return;
            }

            if (!ReferenceEquals(_read, read))
            {
                return;
            }

            (LeftState, RightState) = (leftGit, rightGit);

            if (LeftState is not null || RightState is not null)
            {
                _logger.GitStateRead(SyncGitText.FormatBranch(LeftState), SyncGitText.FormatBranch(RightState));
            }

            ResetHistory();
            NotifyChanged();

            if (GitHistoryExpanded)
            {
                await LoadHistoryAsync();
            }
        }
        finally
        {
            if (ReferenceEquals(_read, read))
            {
                _read = null;
            }
        }
    }

    internal void Clear()
    {
        CancelRead();
        _leftPath = null;
        _rightPath = null;
        LeftState = null;
        RightState = null;
        GitHistoryExpanded = false;
        ResetHistory();
        NotifyChanged();
    }

    internal async Task<string?> OfferToSkipAsync(ComparisonResult result, Func<string> exclusions)
    {
        if (_gitPromptDeclined)
        {
            return null;
        }

        var gitFolders = CountGitDirectories(result.Root);

        if (gitFolders == 0)
        {
            return null;
        }

        var choice = _settings.GetEnum(SettingsKeys.SyncGitFolders, GitFolderPromptChoice.Ask);

        if (choice == GitFolderPromptChoice.Keep)
        {
            return null;
        }

        if (choice == GitFolderPromptChoice.Ask)
        {
            var prompt = new GitFolderPromptViewModel(gitFolders);
            var skip = await _dialogs.ShowAsync(prompt);

            if (prompt.Choice != GitFolderPromptChoice.Ask)
            {
                _settings.SetEnum(SettingsKeys.SyncGitFolders, prompt.Choice);
            }

            if (!skip)
            {
                _gitPromptDeclined = true;
                return null;
            }
        }

        var current = exclusions();
        var updated = AddGitExclusion(current);

        if (string.Equals(updated, current, StringComparison.Ordinal))
        {
            return null;
        }

        _logger.SyncGitFoldersSkipped(gitFolders);

        return updated;
    }

    internal static string AddGitExclusion(string exclusions)
    {
        var parts = exclusions.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Any(static part => string.Equals(part, ".git", StringComparison.OrdinalIgnoreCase)))
        {
            return exclusions;
        }

        return string.IsNullOrWhiteSpace(exclusions) ? ".git" : $"{exclusions.TrimEnd()},.git";
    }

    private static int CountGitDirectories(DirectoryComparison dir)
    {
        var count = 0;

        foreach (var sub in dir.SubDirectories)
        {
            if (string.Equals(sub.Name, ".git", StringComparison.OrdinalIgnoreCase))
            {
                count++;
                continue;
            }

            count += CountGitDirectories(sub);
        }

        return count;
    }

    private static string FormatAge(TimeSpan span)
    {
        if (span.TotalDays >= 1)
        {
            return LocalizationSource.Instance.Format("Sync.Git.AgeDays", (int)span.TotalDays);
        }

        if (span.TotalHours >= 1)
        {
            return LocalizationSource.Instance.Format("Sync.Git.AgeHours", (int)span.TotalHours);
        }

        return span.TotalMinutes >= 1
            ? LocalizationSource.Instance.Format("Sync.Git.AgeMinutes", (int)span.TotalMinutes)
            : LocalizationSource.Instance.Get("Sync.Git.AgeLessThanMinute");
    }

    [RelayCommand]
    private async Task ToggleGitHistoryAsync()
    {
        GitHistoryExpanded = !GitHistoryExpanded;
        OnPropertyChanged(nameof(GitHistoryExpanded));
        OnPropertyChanged(nameof(GitHistoryIconKind));

        if (GitHistoryExpanded && !_gitHistoryLoaded)
        {
            await LoadHistoryAsync();
        }
    }

    private async Task LoadHistoryAsync()
    {
        if (_leftPath is not { } left || _rightPath is not { } right)
        {
            return;
        }

        var count = GitHistoryCount;
        var generation = ++_historyGeneration;
        IReadOnlyList<GitCommit> leftLog;
        IReadOnlyList<GitCommit> rightLog;

        try
        {
            (leftLog, rightLog) = await Task.Run(
                async () => (await _git.ReadHistoryAsync(left, count, CancellationToken.None), await _git.ReadHistoryAsync(right, count, CancellationToken.None)),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.GitStateFailed(ex.Unwrap());
            leftLog = [];
            rightLog = [];
        }

        if (generation != _historyGeneration)
        {
            return;
        }

        (LeftGitLog, RightGitLog) = (leftLog, rightLog);
        _gitHistoryLoaded = true;
        NotifyChanged();
    }

    private void CancelRead()
    {
        _historyGeneration++;
        var read = _read;
        _read = null;
        read?.Cancel();
    }

    private void ResetHistory()
    {
        LeftGitLog = [];
        RightGitLog = [];
        _gitHistoryLoaded = false;
    }

    private static readonly string[] ChangedProperties =
    [
        nameof(HasGit), nameof(LeftIsRepo), nameof(RightIsRepo),
        nameof(LeftGitBranch), nameof(RightGitBranch), nameof(LeftGitHead), nameof(RightGitHead),
        nameof(LeftGitDirty), nameof(RightGitDirty), nameof(LeftGitIsDirty), nameof(RightGitIsDirty),
        nameof(LeftGitUpstream), nameof(RightGitUpstream), nameof(GitInSync), nameof(GitShowsNewer),
        nameof(GitVerdictIconKind), nameof(GitVerdictText), nameof(GitTooltip),
        nameof(LeftGitLog), nameof(RightGitLog), nameof(GitHistoryExpanded), nameof(GitHistoryIconKind),
        nameof(LeftGitLogEmpty), nameof(RightGitLogEmpty), nameof(LeftGitLogEmptyText), nameof(RightGitLogEmptyText),
    ];

    private void NotifyChanged(bool notifyListeners = true)
    {
        foreach (var property in ChangedProperties)
        {
            OnPropertyChanged(property);
        }

        if (notifyListeners) { StateChanged?.Invoke(); }
    }

    partial void OnGitHistoryCountChanged(int value)
    {
        OnPropertyChanged(nameof(SelectedGitHistoryCountOption));
        _settings.SetValue(SettingsKeys.SyncGitHistoryCount, value.ToString());

        _gitHistoryLoaded = false;

        if (GitHistoryExpanded && HasGit)
        {
            _ = LoadHistoryAsync();
        }
    }
}
