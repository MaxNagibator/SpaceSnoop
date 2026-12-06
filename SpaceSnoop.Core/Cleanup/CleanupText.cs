namespace SpaceSnoop.Core.Cleanup;

public static class CleanupText
{
    public static string Availability(CleanupAvailability availability)
    {
        return availability switch
        {
            CleanupAvailability.Available => Strings.Cleanup_Availability_Available,
            CleanupAvailability.Missing => Strings.Cleanup_Availability_Missing,
            CleanupAvailability.NeedsAdmin => Strings.Cleanup_Availability_NeedsAdmin,
            CleanupAvailability.Unsupported => Strings.Cleanup_Availability_Unsupported,
            CleanupAvailability.Unsafe => Strings.Cleanup_Availability_Unsafe,
            CleanupAvailability.Failed => Strings.Cleanup_Availability_Failed,
            _ => Strings.Cleanup_Availability_Unknown,
        };
    }
}
