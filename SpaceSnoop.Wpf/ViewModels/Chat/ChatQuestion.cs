namespace SpaceSnoop.Wpf.ViewModels.Chat;

public static class ChatQuestion
{
    public static string ForScanNode(string path, string sizeText, bool isDirectory)
    {
        var size = sizeText.Length > 0 ? $" ({sizeText})" : string.Empty;

        return LocalizationSource.Instance.Format(isDirectory ? "Chat.Question.AskDir" : "Chat.Question.AskFile", path, size);
    }

    public static string ForSyncNode(
        string relativePath,
        ComparisonStatus status,
        bool isDirectory,
        string leftSizeText,
        string rightSizeText,
        string diffReason)
    {
        var kind = LocalizationSource.Instance.Get(isDirectory ? "Chat.Question.KindDir" : "Chat.Question.KindFile");
        var details = DescribeSides(leftSizeText, rightSizeText, diffReason);

        return LocalizationSource.Instance.Format("Chat.Question.AskSyncNode", kind, relativePath, Describe(status), details);
    }

    public static string Describe(ComparisonStatus status)
    {
        return status switch
        {
            ComparisonStatus.LeftOnly => LocalizationSource.Instance.Get("Chat.Question.SyncStatusLeft"),
            ComparisonStatus.RightOnly => LocalizationSource.Instance.Get("Chat.Question.SyncStatusRight"),
            ComparisonStatus.Modified => LocalizationSource.Instance.Get("Chat.Question.SyncStatusModified"),
            ComparisonStatus.Conflict => LocalizationSource.Instance.Get("Chat.Question.SyncStatusConflict"),
            _ => LocalizationSource.Instance.Get("Chat.Question.SyncStatusIdentical"),
        };
    }

    private static string DescribeSides(string leftSizeText, string rightSizeText, string diffReason)
    {
        List<string> parts = [];

        if (leftSizeText.Length > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Chat.Question.LeftSize", leftSizeText));
        }

        if (rightSizeText.Length > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Chat.Question.RightSize", rightSizeText));
        }

        if (diffReason.Length > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Chat.Question.DiffReason", diffReason));
        }

        return parts.Count == 0 ? string.Empty : $" ({string.Join(", ", parts)})";
    }
}
