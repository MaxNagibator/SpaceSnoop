namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanUnreadNote
{
    public static string RestartHint => Strings.ScanNote_Unread_RestartHint;

    public static string? Describe(long unreadDirectories)
    {
        if (unreadDirectories <= 0)
        {
            return null;
        }

        return Strings.Format_ScanNote_Unread_Dir(unreadDirectories);
    }

    public static string Explain(bool isElevated)
    {
        return isElevated
            ? Strings.ScanNote_Unread_ExplainElevated
            : Strings.ScanNote_Unread_ExplainUser;
    }
}
