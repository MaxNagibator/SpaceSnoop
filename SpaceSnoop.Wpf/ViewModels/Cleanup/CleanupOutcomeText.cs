namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

internal static class CleanupOutcomeText
{
    public static string For(CleanupReport report)
    {
        if (report.Cancelled)
        {
            return LocalizationSource.Instance.Get("Cleanup.Outcome.Cancelled");
        }

        if (report.Deleted == 0 && (report.Skipped > 0 || report.Errors.Count > 0))
        {
            return LocalizationSource.Instance.Get("Cleanup.Outcome.CleanFailed");
        }

        if (report.Skipped > 0)
        {
            return LocalizationSource.Instance.Get("Cleanup.Outcome.PartialSkipped");
        }

        return LocalizationSource.Instance.Get(
            report.Errors.Count > 0 ? "Cleanup.Outcome.CompletedWithErrors" : "Cleanup.Outcome.Completed");
    }

    public static string For(DotNetCliOutcome outcome)
    {
        return LocalizationSource.Instance.Get(outcome switch
        {
            DotNetCliOutcome.Cancelled => "Cleanup.Outcome.Cancelled",
            DotNetCliOutcome.TimedOut => "Cleanup.Outcome.TimedOut",
            DotNetCliOutcome.Succeeded => "Cleanup.Outcome.Completed",
            DotNetCliOutcome.LaunchFailed or DotNetCliOutcome.LoggingFailed => "Cleanup.Outcome.ExecFailed",
            _ => "Cleanup.Outcome.CompletedError",
        });
    }
}
