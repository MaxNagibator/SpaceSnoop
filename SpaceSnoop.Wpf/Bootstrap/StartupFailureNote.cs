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
            ? LocalizationSource.Instance.Get("App.StartupFailureIo")
            : LocalizationSource.Instance.Get("App.StartupFailureGeneric");

        var report = logsDirectory is null
            ? LocalizationSource.Instance.Get("App.StartupFailureNoLogs")
            : LocalizationSource.Instance.Format("App.StartupFailureLogsDir", Environment.NewLine, logsDirectory);

        return LocalizationSource.Instance.Format("App.StartupFailureSummary", AppInfo.Name, cause, Environment.NewLine, report);
    }
}
