namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

internal enum CleanupRunStatus
{
    None = 0,
    Cancelled = 1,
    Failed = 2,
    Skipped = 3,
    CompletedWithErrors = 4,
    Completed = 5,
}

internal static class CleanupOutcomeText
{
    public static CleanupRunStatus Classify(int deleted, int skipped, bool hasErrors, bool cancelled)
    {
        if (cancelled)
        {
            return CleanupRunStatus.Cancelled;
        }

        if (deleted == 0 && (skipped > 0 || hasErrors))
        {
            return CleanupRunStatus.Failed;
        }

        if (skipped > 0)
        {
            return CleanupRunStatus.Skipped;
        }

        return hasErrors ? CleanupRunStatus.CompletedWithErrors : CleanupRunStatus.Completed;
    }

    public static string For(CleanupReport report) =>
        For(Classify(report.Deleted, report.Skipped, report.Errors.Count > 0, report.Cancelled));

    public static string For(CleanupRunStatus status) => status switch
    {
        CleanupRunStatus.Cancelled => Strings.Cleanup_Outcome_Cancelled,
        CleanupRunStatus.Failed => Strings.Cleanup_Outcome_CleanFailed,
        CleanupRunStatus.Skipped => Strings.Cleanup_Outcome_PartialSkipped,
        CleanupRunStatus.CompletedWithErrors => Strings.Cleanup_Outcome_CompletedWithErrors,
        _ => Strings.Cleanup_Outcome_Completed,
    };

    public static string For(DotNetCliOutcome outcome)
    {
        return outcome switch
        {
            DotNetCliOutcome.Cancelled => Strings.Cleanup_Outcome_Cancelled,
            DotNetCliOutcome.TimedOut => Strings.Cleanup_Outcome_TimedOut,
            DotNetCliOutcome.Succeeded => Strings.Cleanup_Outcome_Completed,
            DotNetCliOutcome.LaunchFailed or DotNetCliOutcome.LoggingFailed => Strings.Cleanup_Outcome_ExecFailed,
            _ => Strings.Cleanup_Outcome_CompletedError,
        };
    }
}
