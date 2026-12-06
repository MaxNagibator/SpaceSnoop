using KeepShell.Diagnostics;

namespace SpaceSnoop.Wpf.Diagnostics;

public static class PerformanceText
{
    public static string Summary(PerformanceSnapshot snapshot, PerformanceOperation? current)
    {
        var parts = new List<string>(3)
        {
            snapshot.UiPeakMs >= AppDefaults.PerformanceHitchMs
                ? LocalizationSource.Instance.Format("Perf.Summary.DelayPeak", Math.Round(snapshot.UiDelayMs), Math.Round(snapshot.UiPeakMs))
                : LocalizationSource.Instance.Format("Perf.Summary.Delay", Math.Round(snapshot.UiDelayMs)),
            LocalizationSource.Instance.Format("Perf.Summary.Memory", SizeFormatter.Format(snapshot.ManagedBytes)),
        };

        if (Operation(current) is { } operation)
        {
            parts.Add(operation);
        }

        return string.Join(" · ", parts);
    }

    public static string Delay(double lastMs, double peakMs)
    {
        return LocalizationSource.Instance.Format("Perf.Delay", Math.Round(lastMs), Math.Round(peakMs));
    }

    public static string Memory(long managedBytes, long workingSetBytes)
    {
        return LocalizationSource.Instance.Format("Perf.Memory", SizeFormatter.Format(managedBytes), SizeFormatter.Format(workingSetBytes));
    }

    public static string Collections(int gen0, int gen1, int gen2)
    {
        return LocalizationSource.Instance.Format("Perf.Collections", gen0, gen1, gen2);
    }

    public static PerformanceOperationTile TileOperation(PerformanceOperation? current, PerformanceOperation? last)
    {
        if (current is { } running)
        {
            return new(
                LocalizationSource.Instance.Format("Perf.Tile.Running", running.Name),
                Elapsed(running.Elapsed),
                Volume(running),
                RunningRate(running),
                Traversal(running),
                TraversalDetail(running));
        }

        if (last is { } finished)
        {
            return new(
                LocalizationSource.Instance.Format("Perf.Tile.LastRun", finished.Name),
                Elapsed(finished.Elapsed),
                Volume(finished),
                Rate(finished) ?? LocalizationSource.Instance.Get("Perf.Tile.TooShort"),
                Traversal(finished),
                TraversalDetail(finished));
        }

        return new(
            LocalizationSource.Instance.Get("Perf.Tile.EmptyTitle"),
            LocalizationSource.Instance.Get("Perf.Tile.EmptyValue"),
            LocalizationSource.Instance.Get("Perf.Tile.EmptyVolume"),
            LocalizationSource.Instance.Get("Perf.Tile.EmptyRate"));
    }

    public static string? Operation(PerformanceOperation? operation)
    {
        if (operation is null)
        {
            return null;
        }

        var parts = new List<string>(3)
        {
            operation.Name,
        };

        if (Rate(operation) is { } rate)
        {
            parts.Add(rate);
        }

        if (operation.Remaining() is { } remaining)
        {
            parts.Add(LocalizationSource.Instance.Format("Perf.Remaining", Duration(remaining)));
        }

        return string.Join(" · ", parts);
    }

    public static string? Rate(PerformanceOperation? operation)
    {
        if (operation is null)
        {
            return null;
        }

        var parts = new List<string>(2);

        if (operation.ItemsPerSecond is { } items)
        {
            parts.Add(LocalizationSource.Instance.Format("Perf.RatePerSec", items, LocalizationSource.Instance.PluralWord((long)items, "Perf.File")));
        }

        if (!operation.LogicalBytes && operation.BytesPerSecond is { } bytes)
        {
            parts.Add(LocalizationSource.Instance.Format("Perf.BytesPerSec", SizeFormatter.Format((long)bytes)));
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
            parts.Add(LocalizationSource.Instance.Format("Perf.RatePerSec", rate, LocalizationSource.Instance.PluralWord((long)rate, "Perf.Dir")));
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
            LocalizationSource.Instance.PluralFormat(traversal.Parallelism, "Perf.Thread"),
        };

        if (traversal.FailedDirectories > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Perf.InaccessibleDirs", Directories(traversal.FailedDirectories)));
        }

        if (operation.Notes is { HasDrops: true } notes
            && ScanDropNote.Describe(notes.DroppedObjects, notes.UnknownSizeFiles, notes.PartialRecords) is { } drops)
        {
            parts.Add(LocalizationSource.Instance.Format("Perf.MftIncomplete", drops));
        }

        if (parts.Count == 1)
        {
            parts.Add(LocalizationSource.Instance.Get("Perf.NoSkips"));
        }

        return string.Join(" · ", parts);
    }

    public static string? Remaining(PerformanceOperation? operation)
    {
        return operation?.Remaining() is { } remaining ? $"≈ {Duration(remaining)}" : null;
    }

    public static string Elapsed(TimeSpan value)
    {
        if (value.TotalSeconds < 0.05)
        {
            return LocalizationSource.Instance.Get("Perf.ElapsedLt01");
        }

        return value.TotalSeconds < 60
            ? LocalizationSource.Instance.Format("Perf.ElapsedSec", value.TotalSeconds)
            : $"{(int)value.TotalMinutes}:{value.Seconds:D2}";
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
        return string.Format(CoreLoc.CurrentCulture, "{0:N0} {1}", count, LocalizationSource.Instance.PluralWord(count, "Perf.Dir"));
    }

    private static string Volume(PerformanceOperation operation)
    {
        var parts = new List<string>(2);

        if (operation.Items > 0)
        {
            parts.Add(string.Format(CoreLoc.CurrentCulture, "{0:N0} {1}", operation.Items, LocalizationSource.Instance.PluralWord(operation.Items, "Perf.File")));
        }

        if (operation.Bytes > 0)
        {
            parts.Add(SizeFormatter.Format(operation.Bytes));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : LocalizationSource.Instance.Get("Perf.VolumeNotReported");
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
            parts.Add(LocalizationSource.Instance.Format("Perf.Remaining", remaining));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : LocalizationSource.Instance.Get("Perf.RateTooEarly");
    }
}
