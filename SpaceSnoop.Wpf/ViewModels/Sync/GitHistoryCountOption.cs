namespace SpaceSnoop.Wpf.ViewModels.Sync;

public sealed class GitHistoryCountOption : ObservableObject
{
    private readonly Func<string?>? _tooltipProvider;
    private readonly string? _staticTooltip;

    public GitHistoryCountOption(int count, string text, string? tooltip = null)
    {
        Count = count;
        Text = text;
        _staticTooltip = tooltip;
    }

    private GitHistoryCountOption(int count, string text, Func<string?> tooltipProvider)
    {
        Count = count;
        Text = text;
        _tooltipProvider = tooltipProvider;
        LocalizationSource.Instance.SubscribeWeak(this, static option => option.OnPropertyChanged(nameof(Tooltip)));
    }

    public int Count { get; }

    public string Text { get; }

    public string? Tooltip => _tooltipProvider is not null ? _tooltipProvider() : _staticTooltip;

    public static IReadOnlyList<GitHistoryCountOption> All { get; } =
    [
        new(4, "4", () => LocalizationSource.Instance.Format("Sync.Git.HistoryCountTooltip", 4)),
        new(8, "8", () => LocalizationSource.Instance.Format("Sync.Git.HistoryCountTooltip", 8)),
        new(16, "16", () => LocalizationSource.Instance.Format("Sync.Git.HistoryCountTooltip", 16)),
        new(32, "32", () => LocalizationSource.Instance.Format("Sync.Git.HistoryCountTooltip", 32)),
    ];

    public static GitHistoryCountOption FromCount(int count)
    {
        return All.FirstOrDefault(o => o.Count == count) ?? All[0];
    }
}
