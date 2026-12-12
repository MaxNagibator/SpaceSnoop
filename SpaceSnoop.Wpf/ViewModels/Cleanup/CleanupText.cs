using CoreStrings = SpaceSnoop.Core.Localization.Strings;

namespace SpaceSnoop.Wpf.ViewModels.Cleanup;

internal static class CleanupText
{
    public static string Name(CleanupTarget target) => target.Name ?? (target.Id switch
    {
        "TempFiles" => CoreStrings.Cleanup_Target_TempFiles_Name,
        "SystemTemp" => CoreStrings.Cleanup_Target_SystemTemp_Name,
        "WindowsUpdate" => CoreStrings.Cleanup_Target_WindowsUpdate_Name,
        "DeliveryOptimization" => CoreStrings.Cleanup_Target_DeliveryOptimization_Name,
        "Prefetch" => "Prefetch",
        "Thumbnails" => CoreStrings.Cleanup_Target_Thumbnails_Name,
        "DirectXShaderCache" => CoreStrings.Cleanup_Target_DirectXShaderCache_Name,
        "GpuShaderCache" => CoreStrings.Cleanup_Target_GpuShaderCache_Name,
        "RecycleBin" => CoreStrings.Cleanup_Target_RecycleBin_Name,
        "ErrorReports" => CoreStrings.Cleanup_Target_ErrorReports_Name,
        "WindowsErrorReporting" => CoreStrings.Cleanup_Target_WindowsErrorReporting_Name,
        "LiveKernelReports" => CoreStrings.Cleanup_Target_LiveKernelReports_Name,
        "OldWindowsInstallation" => CoreStrings.Cleanup_Target_OldWindowsInstallation_Name,
        _ => target.Id,
    });

    public static string Description(CleanupTarget target) => target.Description ?? (target.Id switch
    {
        "TempFiles" => CoreStrings.Cleanup_Target_TempFiles_Description,
        "SystemTemp" => CoreStrings.Cleanup_Target_SystemTemp_Description,
        "WindowsUpdate" => CoreStrings.Cleanup_Target_WindowsUpdate_Description,
        "DeliveryOptimization" => CoreStrings.Cleanup_Target_DeliveryOptimization_Description,
        "Prefetch" => CoreStrings.Cleanup_Target_Prefetch_Description,
        "Thumbnails" => CoreStrings.Cleanup_Target_Thumbnails_Description,
        "DirectXShaderCache" => CoreStrings.Cleanup_Target_DirectXShaderCache_Description,
        "GpuShaderCache" => CoreStrings.Cleanup_Target_GpuShaderCache_Description,
        "RecycleBin" => CoreStrings.Cleanup_Target_RecycleBin_Description,
        "ErrorReports" => CoreStrings.Cleanup_Target_ErrorReports_Description,
        "WindowsErrorReporting" => CoreStrings.Cleanup_Target_WindowsErrorReporting_Description,
        "LiveKernelReports" => CoreStrings.Cleanup_Target_LiveKernelReports_Description,
        "OldWindowsInstallation" => CoreStrings.Cleanup_Target_OldWindowsInstallation_Description,
        _ => string.Empty,
    });

    public static string Availability(CleanupAvailability availability)
    {
        return availability switch
        {
            CleanupAvailability.Available => CoreStrings.Cleanup_Availability_Available,
            CleanupAvailability.Missing => CoreStrings.Cleanup_Availability_Missing,
            CleanupAvailability.NeedsAdmin => CoreStrings.Cleanup_Availability_NeedsAdmin,
            CleanupAvailability.Unsupported => CoreStrings.Cleanup_Availability_Unsupported,
            CleanupAvailability.Unsafe => CoreStrings.Cleanup_Availability_Unsafe,
            CleanupAvailability.Failed => CoreStrings.Cleanup_Availability_Failed,
            _ => CoreStrings.Cleanup_Availability_Unknown,
        };
    }
}
