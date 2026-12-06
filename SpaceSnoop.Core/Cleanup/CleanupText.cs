namespace SpaceSnoop.Core.Cleanup;

public static class CleanupText
{
    public static string Availability(CleanupAvailability availability, bool english = false)
    {
        return availability switch
        {
            CleanupAvailability.Available => english ? Strings.English.Cleanup_Availability_Available : Strings.Cleanup_Availability_Available,
            CleanupAvailability.Missing => english ? Strings.English.Cleanup_Availability_Missing : Strings.Cleanup_Availability_Missing,
            CleanupAvailability.NeedsAdmin => english ? Strings.English.Cleanup_Availability_NeedsAdmin : Strings.Cleanup_Availability_NeedsAdmin,
            CleanupAvailability.Unsupported => english ? Strings.English.Cleanup_Availability_Unsupported : Strings.Cleanup_Availability_Unsupported,
            CleanupAvailability.Unsafe => english ? Strings.English.Cleanup_Availability_Unsafe : Strings.Cleanup_Availability_Unsafe,
            CleanupAvailability.Failed => english ? Strings.English.Cleanup_Availability_Failed : Strings.Cleanup_Availability_Failed,
            _ => english ? Strings.English.Cleanup_Availability_Unknown : Strings.Cleanup_Availability_Unknown,
        };
    }
}
