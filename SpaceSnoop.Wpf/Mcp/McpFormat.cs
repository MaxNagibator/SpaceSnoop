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
            return LocalizationSource.Instance.Get("Mcp.Format.NoSamples");
        }

        var sampleCount = LocalizationSource.Instance.PluralFormat(snapshot.SampleCount, "Mcp.Format.SampleWord");
        return LocalizationSource.Instance.Format(
            "Mcp.Format.WindowSamples",
            snapshot.ObservedSpanSeconds.ToString("N1", CoreLoc.CurrentCulture),
            sampleCount);
    }

    public static McpPerformanceHistory DescribeHistory(PerformanceHistory history, int requestedSeconds, int requestedPoints)
    {
        var timeline = history.Points
            .Select(static point => new McpPerformancePoint(
                Math.Round(point.AgeMs, 1),
                Math.Round(point.UiDelayMs, 1),
                point.ManagedBytes,
                point.WorkingSetBytes,
                point.Gen0Collections,
                point.Gen1Collections,
                point.Gen2Collections,
                point.Phase))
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

        return new(
            operation.Name,
            operation.Items,
            operation.Bytes,
            SizeFormatter.Format(operation.Bytes),
            Math.Round(operation.Elapsed.TotalSeconds, 1),
            operation.ItemsPerSecond is { } items ? Math.Round(items, 1) : null,
            !operation.LogicalBytes && operation.BytesPerSecond is { } bytes ? Math.Round(bytes, 1) : null,
            operation.Remaining() is { } remaining ? Math.Round(remaining.TotalSeconds, 1) : null,
            PerformanceText.Operation(operation) ?? operation.Name);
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
                    LocalizationSource.Instance.Get("Mcp.Format.DriveNotReady"));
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
                SizeFormatter.Format(total),
                SizeFormatter.Format(free),
                SizeFormatter.Format(used),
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
                LocalizationSource.Instance.Get("Mcp.Format.VerifyWithErrors"),
            SyncVerifyState.Completed => LocalizationSource.Instance.Get("Mcp.Format.VerifyCompleted"),
            SyncVerifyState.Interrupted => LocalizationSource.Instance.Get("Mcp.Format.VerifyInterrupted"),
            _ => LocalizationSource.Instance.Get("Mcp.Format.VerifyDisabled"),
        };
    }

    public static string DescribePage(string? sectionKey)
    {
        return sectionKey switch
        {
            SectionKey.Scan => LocalizationSource.Instance.Get("Shell.Nav.Scan"),
            SectionKey.Sync => LocalizationSource.Instance.Get("Shell.Nav.Sync"),
            SectionKey.Overview => LocalizationSource.Instance.Get("Shell.Nav.Overview"),
            SectionKey.Schedule => LocalizationSource.Instance.Get("Shell.Nav.Schedule"),
            SectionKey.Cleanup => LocalizationSource.Instance.Get("Shell.Nav.Cleanup"),
            SectionKey.Docker => LocalizationSource.Instance.Get("Mcp.Format.PageDocker"),
            SectionKey.Chat => LocalizationSource.Instance.Get("Shell.Nav.Chat"),
            SectionKey.Logs => LocalizationSource.Instance.Get("Shell.Nav.Logs"),
            SectionKey.Performance => LocalizationSource.Instance.Get("Shell.Nav.Diagnostics"),
            SectionKey.About => LocalizationSource.Instance.Get("Shell.Nav.About"),
            SectionKey.Settings => LocalizationSource.Instance.Get("Shell.Nav.Settings"),
            _ => LocalizationSource.Instance.Get("Mcp.Format.PageUnknown"),
        };
    }

    public static async Task<string?> DescribeUnavailableAsync(SyncProfile profile, CancellationToken cancellationToken = default)
    {
        return await OverviewPipeline.ClassifyAsync(profile, cancellationToken).ConfigureAwait(false) switch
        {
            { Status: OverviewRunStatus.Unavailable, Reason: var reason } =>
                reason ?? LocalizationSource.Instance.Get("Mcp.Format.UnavailableMissing"),
            { Status: OverviewRunStatus.Overlap, Reason: var reason } =>
                reason ?? LocalizationSource.Instance.Get("Mcp.Format.UnavailableOverlap"),
            _ => null,
        };
    }

    public static string? DescribeDeferredNavigation(bool deferred)
    {
        return deferred ? LocalizationSource.Instance.Get("Mcp.Format.DeferredNav") : null;
    }
}
