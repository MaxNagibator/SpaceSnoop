namespace SpaceSnoop.Core;

internal static class ScanExecution
{
    public static bool IsVolumeRoot(DirectoryInfo directory) => directory.Parent is null;

    public static DirectorySpace ReadDirectories(
        DiskSpaceCalculator calculator, DirectoryInfo directory, int parallelism, ScanProgress progress, CancellationToken cancel)
    {
        progress.NotifyVolumeReady();
        return parallelism > 1
            ? calculator.CalculateMultithreaded(directory, parallelism, progress, cancel)
            : calculator.Calculate(directory, progress, cancel);
    }
}
