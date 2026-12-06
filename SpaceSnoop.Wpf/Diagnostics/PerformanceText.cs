using KeepShell.Diagnostics;

namespace SpaceSnoop.Wpf.Diagnostics;

public static class PerformanceText
{
    public static string Summary(PerformanceSnapshot snapshot, PerformanceOperation? current)
    {
        var parts = new List<string>(3)
        {
            snapshot.UiPeakMs >= AppDefaults.PerformanceHitchMs
                ? Strings.Format_Perf_Summary_DelayPeak(Math.Round(snapshot.UiDelayMs), Math.Round(snapshot.UiPeakMs))
                : Strings.Format_Perf_Summary_Delay(Math.Round(snapshot.UiDelayMs)),
            Strings.Format_Perf_Summary_Memory(SizeFormatter.Format(snapshot.ManagedBytes)),
        };

        if (Operation(current) is { } operation)
        {
            parts.Add(operation);
        }

        return string.Join(" · ", parts);
    }

    public static string Delay(double lastMs, double peakMs)
    {
        return Strings.Format_Perf_Delay(Math.Round(lastMs), Math.Round(peakMs));
    }

    public static string Memory(long managedBytes, long workingSetBytes)
    {
        return Strings.Format_Perf_Memory(SizeFormatter.Format(managedBytes), SizeFormatter.Format(workingSetBytes));
    }

    public static string Collections(int gen0, int gen1, int gen2)
    {
        return Strings.Format_Perf_Collections(gen0, gen1, gen2);
    }

    public static PerformanceOperationTile TileOperation(PerformanceOperation? current, PerformanceOperation? last)
    {
        if (current is { } running)
        {
            return new(
                Strings.Format_Perf_Tile_Running(running.Name),
                Elapsed(running.Elapsed),
                Volume(running),
                RunningRate(running),
                Traversal(running),
                TraversalDetail(running));
        }

        if (last is { } finished)
        {
            return new(
                Strings.Format_Perf_Tile_LastRun(finished.Name),
                Elapsed(finished.Elapsed),
                Volume(finished),
                Rate(finished) ?? Strings.Perf_Tile_TooShort,
                Traversal(finished),
                TraversalDetail(finished));
        }

        return new(
            Strings.Perf_Tile_EmptyTitle,
            Strings.Perf_Tile_EmptyValue,
            Strings.Perf_Tile_EmptyVolume,
            Strings.Perf_Tile_EmptyRate);
    }

    public static string? Operation(PerformanceOperation? operation, bool english = false)
    {
        if (operation is null)
        {
            return null;
        }

        var parts = new List<string>(3)
        {
            operation.Name,
        };

        if (Rate(operation, english) is { } rate)
        {
            parts.Add(rate);
        }

        if (operation.Remaining() is { } remaining)
        {
            parts.Add(english ? Strings.English.Format_Perf_Remaining(Duration(remaining)) : Strings.Format_Perf_Remaining(Duration(remaining)));
        }

        return string.Join(" · ", parts);
    }

    public static string? Rate(PerformanceOperation? operation, bool english = false)
    {
        if (operation is null)
        {
            return null;
        }

        var parts = new List<string>(2);

        if (operation.ItemsPerSecond is { } items)
        {
            parts.Add(english
                ? Strings.English.Format_Perf_RatePerSec(items, (long)items == 1 ? "file" : "files")
                : Strings.Format_Perf_RatePerSec(items, Plural.Word((long)items, Strings.Perf_File)));
        }

        if (!operation.LogicalBytes && operation.BytesPerSecond is { } bytes)
        {
            parts.Add(english
                ? Strings.English.Format_Perf_BytesPerSec(SizeFormatter.FormatEnglish((long)bytes))
                : Strings.Format_Perf_BytesPerSec(SizeFormatter.Format((long)bytes)));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }

    public static string? Traversal(PerformanceOperation? operation)
    {
        if (operation?.Traversal is not { } traversal)
        {
            return null;
        }

        var parts = new List<string>(2)
        {
            Directories(traversal.Directories),
        };

        if (operation.DirectoriesPerSecond is { } rate)
        {
            parts.Add(Strings.Format_Perf_RatePerSec(rate, Plural.Word((long)rate, Strings.Perf_Dir)));
        }

        return string.Join(" · ", parts);
    }

    public static string? TraversalDetail(PerformanceOperation? operation)
    {
        if (operation?.Traversal is not { } traversal)
        {
            return null;
        }

        var parts = new List<string>(3)
        {
            Plural.Format(traversal.Parallelism, Strings.Perf_Thread),
        };

        if (traversal.FailedDirectories > 0)
        {
            parts.Add(Strings.Format_Perf_InaccessibleDirs(Directories(traversal.FailedDirectories)));
        }

        if (operation.Notes is { HasDrops: true } notes
            && ScanDropNote.Describe(notes.DroppedObjects, notes.UnknownSizeFiles, notes.PartialRecords) is { } drops)
        {
            parts.Add(Strings.Format_Perf_MftIncomplete(drops));
        }

        if (parts.Count == 1)
        {
            parts.Add(Strings.Perf_NoSkips);
        }

        return string.Join(" · ", parts);
    }

    public static string? Remaining(PerformanceOperation? operation)
    {
        return operation?.Remaining() is { } remaining ? $"≈ {Duration(remaining)}" : null;
    }

    public static string Elapsed(TimeSpan value)
    {
        return ScanSummaryData.FormatElapsed(value);
    }

    public static string Duration(TimeSpan value)
    {
        if (value < TimeSpan.Zero)
        {
            value = TimeSpan.Zero;
        }

        return value.TotalHours >= 1
            ? $"{(int)value.TotalHours}:{value.Minutes:00}:{value.Seconds:00}"
            : $"{value.Minutes}:{value.Seconds:00}";
    }

    private static string Directories(long count)
    {
        return $"{count:N0} {Plural.Word(count, Strings.Perf_Dir)}";
    }

    private static string Volume(PerformanceOperation operation)
    {
        var parts = new List<string>(2);

        if (operation.Items > 0)
        {
            parts.Add($"{operation.Items:N0} {Plural.Word(operation.Items, Strings.Perf_File)}");
        }

        if (operation.Bytes > 0)
        {
            parts.Add(SizeFormatter.Format(operation.Bytes));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : Strings.Perf_VolumeNotReported;
    }

    private static string RunningRate(PerformanceOperation operation)
    {
        var parts = new List<string>(2);

        if (Rate(operation) is { } rate)
        {
            parts.Add(rate);
        }

        if (Remaining(operation) is { } remaining)
        {
            parts.Add(Strings.Format_Perf_Remaining(remaining));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : Strings.Perf_RateTooEarly;
    }
}
