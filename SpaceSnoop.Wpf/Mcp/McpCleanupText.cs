namespace SpaceSnoop.Wpf.Mcp;

internal static class McpCleanupText
{
    public static string Name(CleanupTarget target) => target.Name ?? (target.Id switch
    {
        "TempFiles" => "Temporary files",
        "SystemTemp" => "System temporary files",
        "WindowsUpdate" => "Windows Update cache",
        "DeliveryOptimization" => "Delivery Optimization cache",
        "Prefetch" => "Prefetch",
        "Thumbnails" => "Thumbnail cache",
        "DirectXShaderCache" => "DirectX shader cache",
        "GpuShaderCache" => "GPU shader cache",
        "RecycleBin" => "Recycle Bin",
        "ErrorReports" => "Error reports",
        "WindowsErrorReporting" => "System error reports",
        "LiveKernelReports" => "Kernel and driver crash dumps",
        "OldWindowsInstallation" => "Previous Windows installation",
        _ => target.Id,
    });

    public static string Description(CleanupTarget target) => target.Description ?? (target.Id switch
    {
        "TempFiles" => "Current user's %TEMP% directory",
        "SystemTemp" => "Windows\\Temp directory",
        "WindowsUpdate" => "Downloaded Windows Update packages",
        "DeliveryOptimization" => "Windows Update and Store packages cached by Delivery Optimization",
        "Prefetch" => "Application prefetch data; Windows recreates it automatically",
        "Thumbnails" => "Explorer thumbcache_* files",
        "DirectXShaderCache" => "Compiled DirectX shaders – games and apps recreate them automatically",
        "GpuShaderCache" => "Compiled NVIDIA, AMD, and Intel driver shaders – rebuilt automatically",
        "RecycleBin" => "Deleted files across all volumes",
        "ErrorReports" => "Crash dumps of terminated applications",
        "WindowsErrorReporting" => "Windows Error Reporting archive and report queue",
        "LiveKernelReports" => "Non-fatal kernel and GPU driver dumps in Windows\\LiveKernelReports",
        "OldWindowsInstallation" => "Windows.old directory, removed via built-in Windows Disk Cleanup",
        _ => string.Empty,
    });

    public static string Availability(CleanupAvailability availability) => availability switch
    {
        CleanupAvailability.Available => "available",
        CleanupAvailability.Missing => "folder missing",
        CleanupAvailability.NeedsAdmin => "administrator rights required",
        CleanupAvailability.Unsupported => "cleaned by Windows built-in tool",
        CleanupAvailability.Unsafe => "path leads to volume root or outside via link – cleanup blocked",
        CleanupAvailability.Failed => "failed to inspect",
        _ => "not measured",
    };

    public static string Summarize(int deleted, long freed, bool cancelled, bool binClearedDespiteCancel, int skipped, bool hasErrors)
    {
        var status = CleanupOutcomeText.Classify(deleted, skipped, hasErrors, cancelled) switch
        {
            CleanupRunStatus.Cancelled => "Cancelled",
            CleanupRunStatus.Failed => "Failed to clean",
            CleanupRunStatus.Skipped => "Completed with skipped items",
            CleanupRunStatus.CompletedWithErrors => "Completed with errors",
            _ => "Completed",
        };
        var text = FormattableString.Invariant($"{status}: deleted {deleted}, freed {SizeFormatter.FormatEnglish(freed)}");
        if (skipped > 0)
        {
            text += FormattableString.Invariant($". Skipped {skipped}");
        }

        return binClearedDespiteCancel
            ? $"{text}. Cancel did not stop Windows Recycle Bin cleanup: that step is atomic."
            : $"{text}.";
    }
}
