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
                Name = CoreLoc.Get("Cleanup.Target.TempFiles.Name"),
                Description = CoreLoc.Get("Cleanup.Target.TempFiles.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.GetTempPath(),
                MinimumAge = age,
            },
            new()
            {
                Id = "SystemTemp",
                Name = CoreLoc.Get("Cleanup.Target.SystemTemp.Name"),
                Description = CoreLoc.Get("Cleanup.Target.SystemTemp.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "Temp"),
                MinimumAge = age,
            },
            new()
            {
                Id = "WindowsUpdate",
                Name = CoreLoc.Get("Cleanup.Target.WindowsUpdate.Name"),
                Description = CoreLoc.Get("Cleanup.Target.WindowsUpdate.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, @"SoftwareDistribution\Download"),
                MinimumAge = age,
            },
            new()
            {
                Id = "DeliveryOptimization",
                Name = CoreLoc.Get("Cleanup.Target.DeliveryOptimization.Name"),
                Description = CoreLoc.Get("Cleanup.Target.DeliveryOptimization.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, @"ServiceProfiles\NetworkService\AppData\Local\Microsoft\Windows\DeliveryOptimization\Cache"),
                MinimumAge = age,
            },
            new()
            {
                Id = "Prefetch",
                Name = CoreLoc.Get("Cleanup.Target.Prefetch.Name"),
                Description = CoreLoc.Get("Cleanup.Target.Prefetch.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "Prefetch"),
                MinimumAge = age,
            },
            new()
            {
                Id = "Thumbnails",
                Name = CoreLoc.Get("Cleanup.Target.Thumbnails.Name"),
                Description = CoreLoc.Get("Cleanup.Target.Thumbnails.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, @"Microsoft\Windows\Explorer"),
                SearchPattern = "thumbcache_*",
                Recursive = false,
                MinimumAge = age,
            },
            new()
            {
                Id = "DirectXShaderCache",
                Name = CoreLoc.Get("Cleanup.Target.DirectXShaderCache.Name"),
                Description = CoreLoc.Get("Cleanup.Target.DirectXShaderCache.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, "D3DSCache"),
                MinimumAge = age,
            },
            new()
            {
                Id = "GpuShaderCache",
                Name = CoreLoc.Get("Cleanup.Target.GpuShaderCache.Name"),
                Description = CoreLoc.Get("Cleanup.Target.GpuShaderCache.Description"),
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
                Name = CoreLoc.Get("Cleanup.Target.RecycleBin.Name"),
                Description = CoreLoc.Get("Cleanup.Target.RecycleBin.Description"),
                Kind = CleanupTargetKind.RecycleBin,
                MinimumAge = TimeSpan.Zero,
            },
            new()
            {
                Id = "ErrorReports",
                Name = CoreLoc.Get("Cleanup.Target.ErrorReports.Name"),
                Description = CoreLoc.Get("Cleanup.Target.ErrorReports.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(localAppData, "CrashDumps"),
                MinimumAge = age,
            },
            new()
            {
                Id = "WindowsErrorReporting",
                Name = CoreLoc.Get("Cleanup.Target.WindowsErrorReporting.Name"),
                Description = CoreLoc.Get("Cleanup.Target.WindowsErrorReporting.Description"),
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
                Name = CoreLoc.Get("Cleanup.Target.LiveKernelReports.Name"),
                Description = CoreLoc.Get("Cleanup.Target.LiveKernelReports.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(windows, "LiveKernelReports"),
                SearchPattern = "*.dmp",
                MinimumAge = age,
            },
            new()
            {
                Id = "OldWindowsInstallation",
                Name = CoreLoc.Get("Cleanup.Target.OldWindowsInstallation.Name"),
                Description = CoreLoc.Get("Cleanup.Target.OldWindowsInstallation.Description"),
                Kind = CleanupTargetKind.Directory,
                Path = Path.Combine(systemDrive, "Windows.old"),
                Supported = false,
                MinimumAge = TimeSpan.Zero,
            },
        ];
    }

    public static string NameFor(CleanupTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var key = $"Cleanup.Target.{target.Id}.Name";
        var localized = CoreLoc.Get(key);
        return string.Equals(localized, key, StringComparison.Ordinal) ? target.Name : localized;
    }

    public static string DescriptionFor(CleanupTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        var key = $"Cleanup.Target.{target.Id}.Description";
        var localized = CoreLoc.Get(key);
        return string.Equals(localized, key, StringComparison.Ordinal) ? target.Description : localized;
    }
}
