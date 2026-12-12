namespace SpaceSnoop.Core.Localization;

public static class SyncPlanFreshnessText
{
    public static string? Refusal(SyncPlanFreshnessState state) => (state.Freshness, state.Cancelled) switch
    {
        (SyncPlanFreshness.Fresh, _) => null,
        (SyncPlanFreshness.Applied, _) => Strings.SyncPlanFreshness_Applied,
        (SyncPlanFreshness.PartiallyApplied, true) => Strings.Format_SyncPlanFreshness_PartiallyAppliedCancelled(state.ErrorCount, state.MismatchCount),
        (SyncPlanFreshness.PartiallyApplied, false) => Strings.Format_SyncPlanFreshness_PartiallyApplied(state.ErrorCount, state.MismatchCount),
        (SyncPlanFreshness.Interrupted, true) => Strings.SyncPlanFreshness_InterruptedCancelled,
        (SyncPlanFreshness.Interrupted, false) => Strings.SyncPlanFreshness_Interrupted,
        _ => Strings.SyncPlanFreshness_None,
    };
}
