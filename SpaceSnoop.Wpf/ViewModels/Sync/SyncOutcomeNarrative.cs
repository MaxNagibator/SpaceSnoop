namespace SpaceSnoop.Wpf.ViewModels.Sync;

internal static class SyncOutcomeNarrative
{
    internal static (string Title, string Message)? DescribeProblems(SyncReport report)
    {
        const int MaxShown = 20;

        if (report.Errors.Count > 0)
        {
            var list = string.Join(Environment.NewLine, report.Errors.Take(MaxShown).Select(e => $"  {e.RelativePath}: {e.Message}"));

            if (report.Errors.Count > MaxShown)
            {
                list += Environment.NewLine + "  " + Strings.Format_Sync_Outcome_AndMore(report.Errors.Count - MaxShown);
            }

            return (Strings.Sync_Outcome_ErrorsTitle, Strings.Format_Sync_Outcome_ErrorsMessage(Environment.NewLine, list));
        }

        if (report.Mismatches.Count > 0)
        {
            var list = string.Join(Environment.NewLine, report.Mismatches.Take(MaxShown).Select(m => $"  {m.RelativePath}: {m.Reason}"));

            if (report.Mismatches.Count > MaxShown)
            {
                list += Environment.NewLine + "  " + Strings.Format_Sync_Outcome_AndMore(report.Mismatches.Count - MaxShown);
            }

            return (Strings.Sync_Outcome_MismatchTitle, Strings.Format_Sync_Outcome_MismatchMessage(Environment.NewLine, list));
        }

        return null;
    }

    internal static (string Message, StatusSeverity Severity) DescribeToast(SyncReport report)
    {
        var toastVolume = report.CopiedBytes > 0 ? $" · {SizeFormatter.Format(report.CopiedBytes)}" : string.Empty;

        var message = report switch
        {
            { Errors.Count: > 0 } => Strings.Format_Sync_Outcome_ToastErrors(report.SuccessCount.ToString("N0"), report.Errors.Count.ToString("N0")),
            { Mismatches.Count: > 0 } => Strings.Format_Sync_Outcome_ToastMismatches(report.SuccessCount.ToString("N0"), report.Mismatches.Count.ToString("N0")),
            { Cancelled: true } => Strings.Format_Sync_Outcome_ToastCancelled(report.SuccessCount.ToString("N0"), toastVolume),
            _ => Strings.Format_Sync_Outcome_ToastCompleted(report.SuccessCount.ToString("N0"), toastVolume),
        };

        var severity = report switch
        {
            { Errors.Count: > 0 } => StatusSeverity.Error,
            { Mismatches.Count: > 0 } or { Cancelled: true } => StatusSeverity.Warning,
            _ => StatusSeverity.Success,
        };

        return (message, severity);
    }
}
