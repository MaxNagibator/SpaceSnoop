namespace SpaceSnoop.Core.Cleanup;

public static class CleanupCatalog
{
    public static IReadOnlyList<CleanupTarget> BuildDefault(TimeSpan? minimumAge = null, bool english = false)
    {
        var age = minimumAge ?? CleanupTarget.DefaultMinimumAge;
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roamingAppData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var localLowAppData = Path.Combine(userProfile, @"AppData\LocalLow");
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var systemDrive = Path.GetPathRoot(windows) ?? @"C:\";

        return
        [
            new()
            {
                Id = "TempFiles",
                Name = english ? Strings.English.Cleanup_Target_TempFiles_Name : Strings.Cleanup_Target_TempFiles_Name,
                Description = english ? Strings.English.Cleanup_Target_TempFiles_Description : Strings.Cleanup_Target_TempFiles_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.GetTempPath(),
                MinimumAge = age,
            },
            new()
            {
                Id = "SystemTemp",
                Name = english ? Strings.English.Cleanup_Target_SystemTemp_Name : Strings.Cleanup_Target_SystemTemp_Name,
                Description = english ? Strings.English.Cleanup_Target_SystemTemp_Description : Strings.Cleanup_Target_SystemTemp_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "Temp"),
                MinimumAge = age,
            },
            new()
            {
                Id = "WindowsUpdate",
                Name = english ? Strings.English.Cleanup_Target_WindowsUpdate_Name : Strings.Cleanup_Target_WindowsUpdate_Name,
                Description = english ? Strings.English.Cleanup_Target_WindowsUpdate_Description : Strings.Cleanup_Target_WindowsUpdate_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, @"SoftwareDistribution\Download"),
                MinimumAge = age,
            },
            new()
            {
                Id = "DeliveryOptimization",
                Name = english ? Strings.English.Cleanup_Target_DeliveryOptimization_Name : Strings.Cleanup_Target_DeliveryOptimization_Name,
                Description = english ? Strings.English.Cleanup_Target_DeliveryOptimization_Description : Strings.Cleanup_Target_DeliveryOptimization_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"),
                MinimumAge = age,
            },
            new()
            {
                Id = "Prefetch",
                Name = "Prefetch",
                Description = english ? Strings.English.Cleanup_Target_Prefetch_Description : Strings.Cleanup_Target_Prefetch_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "Prefetch"),
                MinimumAge = age,
            },
            new()
            {
                Id = "Thumbnails",
                Name = english ? Strings.English.Cleanup_Target_Thumbnails_Name : Strings.Cleanup_Target_Thumbnails_Name,
                Description = english ? Strings.English.Cleanup_Target_Thumbnails_Description : Strings.Cleanup_Target_Thumbnails_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, @"Microsoft\Windows\Explorer"),
                SearchPattern = "thumbcache_*",
                Recursive = false,
                MinimumAge = age,
            },
            new()
            {
                Id = "DirectXShaderCache",
                Name = english ? Strings.English.Cleanup_Target_DirectXShaderCache_Name : Strings.Cleanup_Target_DirectXShaderCache_Name,
                Description = english ? Strings.English.Cleanup_Target_DirectXShaderCache_Description : Strings.Cleanup_Target_DirectXShaderCache_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, "D3DSCache"),
                MinimumAge = age,
            },
            new()
            {
                Id = "GpuShaderCache",
                Name = english ? Strings.English.Cleanup_Target_GpuShaderCache_Name : Strings.Cleanup_Target_GpuShaderCache_Name,
                Description = english ? Strings.English.Cleanup_Target_GpuShaderCache_Description : Strings.Cleanup_Target_GpuShaderCache_Description,
                Kind = CleanupTargetKind.Directory,
                Paths =
                [
                    Path.Combine(localAppData, @"NVIDIA\DXCache"),
                    Path.Combine(localAppData, @"NVIDIA\GLCache"),
                    Path.Combine(roamingAppData, @"NVIDIA\ComputeCache"),
                    Path.Combine(localLowAppData, @"NVIDIA\PerDriverVersion\DXCache"),
                    Path.Combine(localAppData, @"NVIDIA Corporation\NV_Cache"),
                    Path.Combine(localAppData, @"AMD\DxCache"),
                    Path.Combine(localAppData, @"AMD\GLCache"),
                    Path.Combine(localAppData, @"AMD\VkCache"),
                    Path.Combine(localLowAppData, @"AMD\DxCache"),
                    Path.Combine(localLowAppData, @"Intel\ShaderCache"),
                    Path.Combine(programData, @"Intel\ShaderCache"),
                ],
                MinimumAge = age,
            },
            new()
            {
                Id = "RecycleBin",
                Name = english ? Strings.English.Cleanup_Target_RecycleBin_Name : Strings.Cleanup_Target_RecycleBin_Name,
                Description = english ? Strings.English.Cleanup_Target_RecycleBin_Description : Strings.Cleanup_Target_RecycleBin_Description,
                Kind = CleanupTargetKind.RecycleBin,
                MinimumAge = TimeSpan.Zero,
            },
            new()
            {
                Id = "ErrorReports",
                Name = english ? Strings.English.Cleanup_Target_ErrorReports_Name : Strings.Cleanup_Target_ErrorReports_Name,
                Description = english ? Strings.English.Cleanup_Target_ErrorReports_Description : Strings.Cleanup_Target_ErrorReports_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, "CrashDumps"),
                MinimumAge = age,
            },
            new()
            {
                Id = "WindowsErrorReporting",
                Name = english ? Strings.English.Cleanup_Target_WindowsErrorReporting_Name : Strings.Cleanup_Target_WindowsErrorReporting_Name,
                Description = english ? Strings.English.Cleanup_Target_WindowsErrorReporting_Description : Strings.Cleanup_Target_WindowsErrorReporting_Description,
                Kind = CleanupTargetKind.Directory,
                Paths =
                [
                    Path.Combine(programData, @"Microsoft\Windows\WER\ReportArchive"),
                    Path.Combine(programData, @"Microsoft\Windows\WER\ReportQueue"),
                    Path.Combine(programData, @"Microsoft\Windows\WER\Temp"),
                ],
                MinimumAge = age,
            },
            new()
            {
                Id = "LiveKernelReports",
                Name = english ? Strings.English.Cleanup_Target_LiveKernelReports_Name : Strings.Cleanup_Target_LiveKernelReports_Name,
                Description = english ? Strings.English.Cleanup_Target_LiveKernelReports_Description : Strings.Cleanup_Target_LiveKernelReports_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "LiveKernelReports"),
                SearchPattern = "*.dmp",
                MinimumAge = age,
            },
            new()
            {
                Id = "OldWindowsInstallation",
                Name = english ? Strings.English.Cleanup_Target_OldWindowsInstallation_Name : Strings.Cleanup_Target_OldWindowsInstallation_Name,
                Description = english ? Strings.English.Cleanup_Target_OldWindowsInstallation_Description : Strings.Cleanup_Target_OldWindowsInstallation_Description,
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(systemDrive, "Windows.old"),
                Supported = false,
                MinimumAge = TimeSpan.Zero,
            },
        ];
    }
}
