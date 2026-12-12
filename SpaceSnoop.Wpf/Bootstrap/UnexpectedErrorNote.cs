namespace SpaceSnoop.Wpf.Bootstrap;

public static class UnexpectedErrorNote
{
    public static string Describe(string logsDirectory)
    {
        return Strings.Format_App_UnexpectedErrorBody(Environment.NewLine, logsDirectory);
    }
}
