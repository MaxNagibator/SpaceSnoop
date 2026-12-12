namespace SpaceSnoop.Core;

internal readonly record struct ScanSummaryData(string Size, string Files, string Directories)
{
    public static ScanSummaryData From(DirectorySpace result) =>
        new(result.TotalSizeText, result.TotalFileCount.ToString("N0"), result.TotalDirectoryCount.ToString("N0"));

    public static string FormatElapsed(TimeSpan value)
    {
        if (value.TotalSeconds < 0.05)
        {
            return Strings.Format_ScanSummary_ElapsedUnderTenth(0.1);
        }

        return value.TotalSeconds < 60
            ? Strings.Format_ScanSummary_ElapsedSeconds(value.TotalSeconds)
            : $"{(int)value.TotalMinutes}:{value.Seconds:D2}";
    }
}
