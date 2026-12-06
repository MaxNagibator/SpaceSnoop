namespace SpaceSnoop.Core.Cleanup;

public static class CleanupCatalog
{
    public static IReadOnlyList<CleanupTarget> BuildDefault(TimeSpan? minimumAge = null)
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
                Kind = CleanupTargetKind.Directory,
                Path = Path.GetTempPath(),
                MinimumAge = age,
            },
            new()
            {
                Id = "SystemTemp",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "Temp"),
                MinimumAge = age,
            },
            new()
            {
                Id = "WindowsUpdate",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, @"SoftwareDistribution\Download"),
                MinimumAge = age,
            },
            new()
            {
                Id = "DeliveryOptimization",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"),
                MinimumAge = age,
            },
            new()
            {
                Id = "Prefetch",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "Prefetch"),
                MinimumAge = age,
            },
            new()
            {
                Id = "Thumbnails",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, @"Microsoft\Windows\Explorer"),
                SearchPattern = "thumbcache_*",
                Recursive = false,
                MinimumAge = age,
            },
            new()
            {
                Id = "DirectXShaderCache",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, "D3DSCache"),
                MinimumAge = age,
            },
            new()
            {
                Id = "GpuShaderCache",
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
                Kind = CleanupTargetKind.RecycleBin,
                MinimumAge = TimeSpan.Zero,
            },
            new()
            {
                Id = "ErrorReports",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, "CrashDumps"),
                MinimumAge = age,
            },
            new()
            {
                Id = "WindowsErrorReporting",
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
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "LiveKernelReports"),
                SearchPattern = "*.dmp",
                MinimumAge = age,
            },
            new()
            {
                Id = "OldWindowsInstallation",
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(systemDrive, "Windows.old"),
                Supported = false,
                MinimumAge = TimeSpan.Zero,
            },
        ];
    }
}
