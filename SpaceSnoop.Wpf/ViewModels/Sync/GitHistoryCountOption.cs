namespace SpaceSnoop.Wpf.ViewModels.Sync;

public sealed record GitHistoryCountOption(int Count, string Text, string? Tooltip = null)
{
    public static IReadOnlyList<GitHistoryCountOption> All { get; } =
    [
        new(4, "4", Strings.Format_Sync_Git_HistoryCountTooltip(4)),
        new(8, "8", Strings.Format_Sync_Git_HistoryCountTooltip(8)),
        new(16, "16", Strings.Format_Sync_Git_HistoryCountTooltip(16)),
        new(32, "32", Strings.Format_Sync_Git_HistoryCountTooltip(32)),
    ];

    public static GitHistoryCountOption FromCount(int count)
    {
        return All.FirstOrDefault(o => o.Count == count) ?? All[0];
    }
}
