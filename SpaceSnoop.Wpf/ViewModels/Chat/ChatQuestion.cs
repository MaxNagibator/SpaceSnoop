namespace SpaceSnoop.Wpf.ViewModels.Chat;

public static class ChatQuestion
{
    public static string ForScanNode(string path, string sizeText, bool isDirectory)
    {
        var size = sizeText.Length > 0 ? $" ({sizeText})" : string.Empty;

        return isDirectory
            ? Strings.Format_Chat_Question_AskDir(path, size)
            : Strings.Format_Chat_Question_AskFile(path, size);
    }

    public static string ForSyncNode(
        string relativePath,
        ComparisonStatus status,
        bool isDirectory,
        string leftSizeText,
        string rightSizeText,
        string diffReason)
    {
        var kind = isDirectory ? Strings.Chat_Question_KindDir : Strings.Chat_Question_KindFile;
        var details = DescribeSides(leftSizeText, rightSizeText, diffReason);

        return Strings.Format_Chat_Question_AskSyncNode(kind, relativePath, Describe(status), details);
    }

    public static string Describe(ComparisonStatus status)
    {
        return status switch
        {
            ComparisonStatus.LeftOnly => Strings.Chat_Question_SyncStatusLeft,
            ComparisonStatus.RightOnly => Strings.Chat_Question_SyncStatusRight,
            ComparisonStatus.Modified => Strings.Chat_Question_SyncStatusModified,
            ComparisonStatus.Conflict => Strings.Chat_Question_SyncStatusConflict,
            _ => Strings.Chat_Question_SyncStatusIdentical,
        };
    }

    private static string DescribeSides(string leftSizeText, string rightSizeText, string diffReason)
    {
        List<string> parts = [];

        if (leftSizeText.Length > 0)
        {
            parts.Add(Strings.Format_Chat_Question_LeftSize(leftSizeText));
        }

        if (rightSizeText.Length > 0)
        {
            parts.Add(Strings.Format_Chat_Question_RightSize(rightSizeText));
        }

        if (diffReason.Length > 0)
        {
            parts.Add(Strings.Format_Chat_Question_DiffReason(diffReason));
        }

        return parts.Count == 0 ? string.Empty : $" ({string.Join(", ", parts)})";
    }
}
