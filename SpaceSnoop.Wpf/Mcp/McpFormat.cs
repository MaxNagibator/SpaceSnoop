using KeepShell.Diagnostics;
using System.IO;
using System.Security;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpaceSnoop.Wpf.Mcp;

internal static class McpFormat
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters =
        {
            new JsonStringEnumConverter(),
        },
    };

    public static string Serialize<T>(T value)
    {
        return JsonSerializer.Serialize(value, JsonOptions);
    }

    public static TimeSpan SnapshotAge(PerformanceSnapshot snapshot)
    {
        return snapshot.CapturedAtUtc == DateTime.MinValue
            ? TimeSpan.Zero
            : DateTime.UtcNow - snapshot.CapturedAtUtc;
    }

    public static string DescribeWindow(PerformanceSnapshot snapshot)
    {
        if (snapshot.SampleCount == 0)
        {
            return "no samples yet";
        }

        var sampleCount = $"{snapshot.SampleCount.ToString(System.Globalization.CultureInfo.InvariantCulture)} {(snapshot.SampleCount == 1 ? "sample" : "samples")}";
        return string.Format(System.Globalization.CultureInfo.InvariantCulture, "last {0} s ({1}), full history is available via historySeconds", snapshot.ObservedSpanSeconds.ToString("N1", System.Globalization.CultureInfo.InvariantCulture),
            sampleCount);
    }

    public static McpPerformanceHistory DescribeHistory(
        PerformanceHistory history,
        int requestedSeconds,
        int requestedPoints,
        PerformanceOperations operations)
    {
        var timeline = history.Points
            .Select(point => new McpPerformancePoint(
                Math.Round(point.AgeMs, 1),
                Math.Round(point.UiDelayMs, 1),
                point.ManagedBytes,
                point.WorkingSetBytes,
                point.Gen0Collections,
                point.Gen1Collections,
                point.Gen2Collections,
                operations.GetEnglishPhase(point.Phase)))
            .ToList();

        return new(
            history.CapturedAtUtc,
            Math.Round(history.SpanSeconds, 1),
            requestedSeconds,
            requestedPoints,
            timeline.Count,
            history.Folded,
            history.Gen0Collections,
            history.Gen1Collections,
            history.Gen2Collections,
            timeline);
    }

    public static McpPerformanceOperation? DescribeOperation(PerformanceOperation? operation)
    {
        if (operation is null)
        {
            return null;
        }

        var name = operation.EnglishName ?? operation.Name;
        var remaining = operation.Remaining();
        var summary = new List<string>(3) { name };
        if (DescribeRate(operation) is { } rate)
        {
            summary.Add(rate);
        }

        if (remaining is { } timeLeft)
        {
            summary.Add($"remaining {PerformanceText.Duration(timeLeft)}");
        }

        return new(
            name,
            operation.Items,
            operation.Bytes,
            SizeFormatter.FormatEnglish(operation.Bytes),
            Math.Round(operation.Elapsed.TotalSeconds, 1),
            operation.ItemsPerSecond is { } items ? Math.Round(items, 1) : null,
            !operation.LogicalBytes && operation.BytesPerSecond is { } bytes ? Math.Round(bytes, 1) : null,
            remaining is { } duration ? Math.Round(duration.TotalSeconds, 1) : null,
            string.Join(" · ", summary));
    }

    public static string? DescribeRate(PerformanceOperation operation)
    {
        var parts = new List<string>(2);
        if (operation.ItemsPerSecond is { } items)
        {
            parts.Add(FormattableString.Invariant($"{items:N0} {((long)items == 1 ? "file" : "files")}/s"));
        }

        if (!operation.LogicalBytes && operation.BytesPerSecond is { } bytes)
        {
            parts.Add($"{SizeFormatter.FormatEnglish((long)bytes)}/s");
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    public static McpDrive DescribeDrive(DriveInfo drive)
    {
        try
        {
            if (!drive.IsReady)
            {
                return new(
                    drive.Name,
                    string.Empty,
                    drive.DriveType.ToString(),
                    null,
                    false,
                    0,
                    0,
                    0,
                    "–",
                    "–",
                    "–",
                    "drive not ready");
            }

            var total = drive.TotalSize;
            var free = drive.TotalFreeSpace;
            var used = Math.Max(0, total - free);

            return new(
                drive.Name,
                drive.VolumeLabel,
                drive.DriveType.ToString(),
                drive.DriveFormat,
                true,
                total,
                free,
                used,
                SizeFormatter.FormatEnglish(total),
                SizeFormatter.FormatEnglish(free),
                SizeFormatter.FormatEnglish(used),
                null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return new(
                drive.Name,
                string.Empty,
                drive.DriveType.ToString(),
                null,
                false,
                0,
                0,
                0,
                "–",
                "–",
                "–",
                exception.Message);
        }
    }

    public static string DescribeVerifyState(SyncVerifyState state, int errorCount)
    {
        return state switch
        {
            SyncVerifyState.Completed when errorCount > 0 =>
                "verification completed, but it only checks applied actions: paths in errors were skipped and discrepancies remain there",
            SyncVerifyState.Completed => "verification completed: an empty mismatches list means both folders match",
            SyncVerifyState.Interrupted => "verification was interrupted: some paths were not checked, so an empty mismatches list proves nothing",
            _ => "verification is disabled in settings: convergence was not checked",
        };
    }

    public static string DescribePage(string? sectionKey)
    {
        return sectionKey switch
        {
            SectionKey.Scan => "Scan",
            SectionKey.Sync => "Sync",
            SectionKey.Overview => "All Profiles",
            SectionKey.Schedule => "Schedule",
            SectionKey.Cleanup => "Cleanup",
            SectionKey.Docker => "Docker Cleanup",
            SectionKey.Chat => "Chat",
            SectionKey.Logs => "Logs",
            SectionKey.Performance => "Diagnostics",
            SectionKey.About => "About",
            SectionKey.Settings => "Settings",
            _ => "unknown",
        };
    }

    public static async Task<string?> DescribeUnavailableAsync(SyncProfile profile, CancellationToken cancellationToken = default)
    {
        return await OverviewPipeline.ClassifyAsync(profile, cancellationToken).ConfigureAwait(false) switch
        {
            { Status: OverviewRunStatus.Unavailable, Reason: var reason } =>
                reason ?? "folder is unavailable or not specified",
            { Status: OverviewRunStatus.Overlap, Reason: var reason } =>
                reason ?? "folders are identical or nested",
            _ => null,
        };
    }

    public static string? DescribeDeferredNavigation(bool deferred)
    {
        return deferred ? "The page is prepared but not yet shown while a chat turn is active. The user can switch via the ribbon button – still describe the path in text." : null;
    }
}
