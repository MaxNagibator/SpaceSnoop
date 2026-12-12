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

public sealed class SyncPlanStaleException(string message) : InvalidOperationException(message)
{
    public SyncPlanStaleException(SyncPlanFreshnessState state, string? detail = null)
        : this(detail is null ? Describe(state) : $"{detail} {Describe(state)}")
    {
    }

    private static string Describe(SyncPlanFreshnessState state) => (state.Freshness, state.Cancelled) switch
    {
        (SyncPlanFreshness.Applied, _) => "The plan has already been applied – run comparison again.",
        (SyncPlanFreshness.PartiallyApplied, true) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "The plan was partially applied (cancelled, errors: {0:N0}, verification mismatches: {1:N0}) – run comparison again.", state.ErrorCount, state.MismatchCount),
        (SyncPlanFreshness.PartiallyApplied, false) => string.Format(System.Globalization.CultureInfo.InvariantCulture, "The plan was partially applied (errors: {0:N0}, verification mismatches: {1:N0}) – run comparison again.", state.ErrorCount, state.MismatchCount),
        (SyncPlanFreshness.Interrupted, true) => "The run was cancelled and some files may have been transferred – run comparison again.",
        (SyncPlanFreshness.Interrupted, false) => "The run was interrupted by an error and some files may have been transferred – run comparison again.",
        _ => "Comparison has not been run yet.",
    };
}
