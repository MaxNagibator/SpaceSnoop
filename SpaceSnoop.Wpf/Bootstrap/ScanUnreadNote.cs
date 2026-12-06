namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanUnreadNote
{
    public static string RestartHint => LocalizationSource.Instance.Get("ScanNote.Unread.RestartHint");

    public static string? Describe(long unreadDirectories)
    {
        if (unreadDirectories <= 0)
        {
            return null;
        }

        var count = (int)Math.Min(unreadDirectories, int.MaxValue);
        var formatted = LocalizationSource.Instance.PluralFormat(count, "ScanNote.Unread.Dir");

        return LocalizationSource.Instance.Format("ScanNote.Unread.Summary", formatted);
    }

    public static string Explain(bool isElevated)
    {
        return LocalizationSource.Instance.Get(
            isElevated ? "ScanNote.Unread.ExplainElevated" : "ScanNote.Unread.ExplainUser");
    }
}
