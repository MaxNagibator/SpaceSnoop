using System.IO;

namespace SpaceSnoop.Wpf.Bootstrap;

public static class StartupFailureNote
{
    public static string Describe(Exception exception, string? logsDirectory)
    {
        var roots = exception is AggregateException aggregate
            ? aggregate.Flatten().InnerExceptions.Select(static inner => inner.GetBaseException())
            : [exception.GetBaseException()];

        var cause = roots.Any(static root => root is IOException or UnauthorizedAccessException)
            ? Strings.App_StartupFailureIo
            : Strings.App_StartupFailureGeneric;

        var report = logsDirectory is null
            ? Strings.App_StartupFailureNoLogs
            : Strings.Format_App_StartupFailureLogsDir(Environment.NewLine, logsDirectory);

        return Strings.Format_App_StartupFailureSummary(AppInfo.Name, cause, Environment.NewLine, report);
    }
}
