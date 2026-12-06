namespace SpaceSnoop.Core;

public enum SyncPlanFreshness
{
    None = 0,
    Fresh = 1,
    Applied = 2,
    PartiallyApplied = 3,
    Interrupted = 4,
}

public readonly record struct SyncPlanFreshnessState(
    SyncPlanFreshness Freshness,
    int ErrorCount = 0,
    int MismatchCount = 0,
    bool Cancelled = false)
{
    public bool IsExecutable => Freshness == SyncPlanFreshness.Fresh;

    public string? RefusalMessage => DescribeRefusal(english: false);

    public string? DescribeRefusal(bool english) => (Freshness, Cancelled, english) switch
    {
        (SyncPlanFreshness.Fresh, _, _) => null,
        (SyncPlanFreshness.Applied, _, true) => Strings.English.SyncPlanFreshness_Applied,
        (SyncPlanFreshness.Applied, _, false) => Strings.SyncPlanFreshness_Applied,
        (SyncPlanFreshness.PartiallyApplied, true, true) => Strings.English.Format_SyncPlanFreshness_PartiallyAppliedCancelled(ErrorCount, MismatchCount),
        (SyncPlanFreshness.PartiallyApplied, true, false) => Strings.Format_SyncPlanFreshness_PartiallyAppliedCancelled(ErrorCount, MismatchCount),
        (SyncPlanFreshness.PartiallyApplied, false, true) => Strings.English.Format_SyncPlanFreshness_PartiallyApplied(ErrorCount, MismatchCount),
        (SyncPlanFreshness.PartiallyApplied, false, false) => Strings.Format_SyncPlanFreshness_PartiallyApplied(ErrorCount, MismatchCount),
        (SyncPlanFreshness.Interrupted, true, true) => Strings.English.SyncPlanFreshness_InterruptedCancelled,
        (SyncPlanFreshness.Interrupted, true, false) => Strings.SyncPlanFreshness_InterruptedCancelled,
        (SyncPlanFreshness.Interrupted, false, true) => Strings.English.SyncPlanFreshness_Interrupted,
        (SyncPlanFreshness.Interrupted, false, false) => Strings.SyncPlanFreshness_Interrupted,
        _ => english ? Strings.English.SyncPlanFreshness_None : Strings.SyncPlanFreshness_None,
    };

    public SyncPlanFreshnessState AfterComparison()
    {
        return new(SyncPlanFreshness.Fresh);
    }

    public SyncPlanFreshnessState AfterSync(SyncReport? report, bool cancelled)
    {
        if (report is null)
        {
            return new(SyncPlanFreshness.Interrupted, Cancelled: cancelled);
        }

        cancelled |= report.Cancelled;
        var errors = report.Errors.Count;
        var mismatches = report.Mismatches.Count;

        if (errors == 0 && mismatches == 0 && !cancelled)
        {
            return new(SyncPlanFreshness.Applied);
        }

        return new(SyncPlanFreshness.PartiallyApplied, errors, mismatches, cancelled);
    }
}

public sealed class SyncPlanStaleException(string message) : InvalidOperationException(message);
