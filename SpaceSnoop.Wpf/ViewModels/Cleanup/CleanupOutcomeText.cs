namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

internal static class CleanupOutcomeText
{
    public static string For(CleanupReport report, bool english = false)
    {
        if (report.Cancelled)
        {
            return english ? Strings.English.Cleanup_Outcome_Cancelled : Strings.Cleanup_Outcome_Cancelled;
        }

        if (report.Deleted == 0 && (report.Skipped > 0 || report.Errors.Count > 0))
        {
            return english ? Strings.English.Cleanup_Outcome_CleanFailed : Strings.Cleanup_Outcome_CleanFailed;
        }

        if (report.Skipped > 0)
        {
            return english ? Strings.English.Cleanup_Outcome_PartialSkipped : Strings.Cleanup_Outcome_PartialSkipped;
        }

        if (report.Errors.Count > 0)
        {
            return english ? Strings.English.Cleanup_Outcome_CompletedWithErrors : Strings.Cleanup_Outcome_CompletedWithErrors;
        }

        return english ? Strings.English.Cleanup_Outcome_Completed : Strings.Cleanup_Outcome_Completed;
    }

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
