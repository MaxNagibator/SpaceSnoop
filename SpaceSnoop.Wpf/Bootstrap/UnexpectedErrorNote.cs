namespace SpaceSnoop.Wpf.Bootstrap;

public static class UnexpectedErrorNote
{
    public static string Describe(string logsDirectory)
    {
        return LocalizationSource.Instance.Format("App.UnexpectedErrorBody", Environment.NewLine, logsDirectory);
    }
}
