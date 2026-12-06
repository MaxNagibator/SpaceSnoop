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

    public string? RefusalMessage => Freshness switch
    {
        SyncPlanFreshness.Fresh => null,
        SyncPlanFreshness.Applied => CoreLoc.Get("SyncPlanFreshness.Applied"),
        SyncPlanFreshness.PartiallyApplied => Cancelled
            ? CoreLoc.Format("SyncPlanFreshness.PartiallyAppliedCancelled", ErrorCount, MismatchCount)
            : CoreLoc.Format("SyncPlanFreshness.PartiallyApplied", ErrorCount, MismatchCount),
        SyncPlanFreshness.Interrupted => Cancelled
            ? CoreLoc.Get("SyncPlanFreshness.InterruptedCancelled")
            : CoreLoc.Get("SyncPlanFreshness.Interrupted"),
        _ => CoreLoc.Get("SyncPlanFreshness.None"),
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
