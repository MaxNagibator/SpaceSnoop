namespace SpaceSnoop.Core.Cleanup;

public static class CleanupText
{
    public static string Availability(CleanupAvailability availability)
    {
        return availability switch
        {
            CleanupAvailability.Available => CoreLoc.Get("Cleanup.Availability.Available"),
            CleanupAvailability.Missing => CoreLoc.Get("Cleanup.Availability.Missing"),
            CleanupAvailability.NeedsAdmin => CoreLoc.Get("Cleanup.Availability.NeedsAdmin"),
            CleanupAvailability.Unsupported => CoreLoc.Get("Cleanup.Availability.Unsupported"),
            CleanupAvailability.Unsafe => CoreLoc.Get("Cleanup.Availability.Unsafe"),
            CleanupAvailability.Failed => CoreLoc.Get("Cleanup.Availability.Failed"),
            _ => CoreLoc.Get("Cleanup.Availability.Unknown"),
        };
    }
}
