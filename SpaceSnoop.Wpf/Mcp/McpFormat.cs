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
            return Strings.English.Mcp_Format_NoSamples;
        }

        var sampleCount = $"{snapshot.SampleCount.ToString(System.Globalization.CultureInfo.InvariantCulture)} {(snapshot.SampleCount == 1 ? "sample" : "samples")}";
        return Strings.English.Format_Mcp_Format_WindowSamples(snapshot.ObservedSpanSeconds.ToString("N1", System.Globalization.CultureInfo.InvariantCulture),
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
            SizeFormatter.FormatEnglish(operation.Bytes),
            Math.Round(operation.Elapsed.TotalSeconds, 1),
            operation.ItemsPerSecond is { } items ? Math.Round(items, 1) : null,
            !operation.LogicalBytes && operation.BytesPerSecond is { } bytes ? Math.Round(bytes, 1) : null,
            operation.Remaining() is { } remaining ? Math.Round(remaining.TotalSeconds, 1) : null,
            PerformanceText.Operation(operation, english: true) ?? operation.Name);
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
                    Strings.English.Mcp_Format_DriveNotReady);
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
                Strings.English.Mcp_Format_VerifyWithErrors,
            SyncVerifyState.Completed => Strings.English.Mcp_Format_VerifyCompleted,
            SyncVerifyState.Interrupted => Strings.English.Mcp_Format_VerifyInterrupted,
            _ => Strings.English.Mcp_Format_VerifyDisabled,
        };
    }

    public static string DescribePage(string? sectionKey)
    {
        return sectionKey switch
        {
            SectionKey.Scan => Strings.English.Shell_Nav_Scan,
            SectionKey.Sync => Strings.English.Shell_Nav_Sync,
            SectionKey.Overview => Strings.English.Shell_Nav_Overview,
            SectionKey.Schedule => Strings.English.Shell_Nav_Schedule,
            SectionKey.Cleanup => Strings.English.Shell_Nav_Cleanup,
            SectionKey.Docker => Strings.English.Mcp_Format_PageDocker,
            SectionKey.Chat => Strings.English.Shell_Nav_Chat,
            SectionKey.Logs => Strings.English.Shell_Nav_Logs,
            SectionKey.Performance => Strings.English.Shell_Nav_Diagnostics,
            SectionKey.About => Strings.English.Shell_Nav_About,
            SectionKey.Settings => Strings.English.Shell_Nav_Settings,
            _ => Strings.English.Mcp_Format_PageUnknown,
        };
    }

    public static async Task<string?> DescribeUnavailableAsync(SyncProfile profile, CancellationToken cancellationToken = default)
    {
        return await OverviewPipeline.ClassifyAsync(profile, cancellationToken).ConfigureAwait(false) switch
        {
            { Status: OverviewRunStatus.Unavailable, Reason: var reason } =>
                reason ?? Strings.English.Mcp_Format_UnavailableMissing,
            { Status: OverviewRunStatus.Overlap, Reason: var reason } =>
                reason ?? Strings.English.Mcp_Format_UnavailableOverlap,
            _ => null,
        };
    }

    public static string? DescribeDeferredNavigation(bool deferred)
    {
        return deferred ? Strings.English.Mcp_Format_DeferredNav : null;
    }
}
