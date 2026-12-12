using System.IO;

namespace SpaceSnoop.Wpf.Bootstrap;

public static class ScanVolumeNote
{
    public static string Hint => Strings.ScanNote_Volume_Hint;

    public static string Explain(string note)
    {
        return Strings.Format_ScanNote_Volume_Explain(note, Hint);
    }

    public static string? Describe(string scannedPath, long scannedBytes, DriveCapacity? drive)
    {
        if (drive is not { UsedBytes: > 0 } capacity || !IsDriveRoot(scannedPath, capacity.Name))
        {
            return null;
        }

        var difference = scannedBytes - capacity.UsedBytes;

        if (difference <= (capacity.UsedBytes * AppDefaults.ScanVolumeNoteFraction))
        {
            return null;
        }

        return $"≈{SizeFormatter.Format(difference)}";
    }

    private static bool IsDriveRoot(string scannedPath, string driveName)
    {
        if (string.IsNullOrWhiteSpace(scannedPath))
        {
            return false;
        }

        var trimmed = scannedPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return string.Equals(trimmed, driveName, StringComparison.OrdinalIgnoreCase);
    }
}
