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
                list += $"{Environment.NewLine}  {LocalizationSource.Instance.Format("Sync.Outcome.AndMore", report.Errors.Count - MaxShown)}";
            }

            return (
                LocalizationSource.Instance.Get("Sync.Outcome.ErrorsTitle"),
                LocalizationSource.Instance.Format("Sync.Outcome.ErrorsMessage", Environment.NewLine, list));
        }

        if (report.Mismatches.Count > 0)
        {
            var list = string.Join(Environment.NewLine, report.Mismatches.Take(MaxShown).Select(m => $"  {m.RelativePath}: {m.Reason}"));

            if (report.Mismatches.Count > MaxShown)
            {
                list += $"{Environment.NewLine}  {LocalizationSource.Instance.Format("Sync.Outcome.AndMore", report.Mismatches.Count - MaxShown)}";
            }

            return (
                LocalizationSource.Instance.Get("Sync.Outcome.MismatchTitle"),
                LocalizationSource.Instance.Format("Sync.Outcome.MismatchMessage", Environment.NewLine, list));
        }

        return null;
    }

    internal static (string Message, StatusSeverity Severity) DescribeToast(SyncReport report)
    {
        var toastVolume = report.CopiedBytes > 0 ? $" · {SizeFormatter.Format(report.CopiedBytes)}" : string.Empty;

        var message = report switch
        {
            { Errors.Count: > 0 } => LocalizationSource.Instance.Format("Sync.Outcome.ToastErrors", report.SuccessCount.ToString("N0"), report.Errors.Count.ToString("N0")),
            { Mismatches.Count: > 0 } => LocalizationSource.Instance.Format("Sync.Outcome.ToastMismatches", report.SuccessCount.ToString("N0"), report.Mismatches.Count.ToString("N0")),
            { Cancelled: true } => LocalizationSource.Instance.Format("Sync.Outcome.ToastCancelled", report.SuccessCount.ToString("N0"), toastVolume),
            _ => LocalizationSource.Instance.Format("Sync.Outcome.ToastCompleted", report.SuccessCount.ToString("N0"), toastVolume),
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
