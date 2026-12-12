using Serilog;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ILogger = Microsoft.Extensions.Logging.ILogger;

namespace SpaceSnoop.Wpf.Bootstrap.Storage;

public enum SyncLogOrigin
{
    None = 0,
    Scheduled = 1,
    Overview = 2,
    Manual = 3,
    Mcp = 4,
}

public static class SyncLog
{
    private const int SchemaVersion = 1;
    private const string FileGlob = "sync-log*.jsonl";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string FilePath => Path.Combine(AppStorage.DataDirectory, AppInfo.SyncLogFileName);

    internal static IEnumerable<string> EnumerateFiles(string directory) =>
        Directory.EnumerateFiles(directory, LegacySyncLog.FileGlob)
            .Concat(Directory.EnumerateFiles(directory, FileGlob));

    internal static void AppendSafe(SyncLogOrigin origin, string? name, SyncReport report, SyncVerifyState verify, ILogger logger)
    {
        try
        {
            Append(FilePath, origin, name, report, verify, DateTimeOffset.Now);
        }
        catch (Exception exception)
        {
            logger.SyncLogWriteFailed(exception);
        }
    }

    internal static void Append(
        string filePath,
        SyncLogOrigin origin,
        string? name,
        SyncReport report,
        SyncVerifyState verify,
        DateTimeOffset timestamp)
    {
        var run = new SyncLogRun(timestamp, origin, name, report.SuccessCount, report.Errors.Count,
            report.Mismatches.Count, verify, report.Cancelled);
        var entry = new
        {
            Version = SchemaVersion,
            Run = run,
            report.CopiedCount,
            report.DeletedCount,
            report.CopiedBytes,
            report.DeletedBytes,
            report.Applied,
            report.Errors,
            report.Mismatches,
        };

        using var logger = new LoggerConfiguration()
            .WriteTo.File(
                filePath,
                outputTemplate: "{Message:l}{NewLine}",
                fileSizeLimitBytes: AppDefaults.SyncLogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: AppDefaults.SyncLogRetainedFileCount,
                shared: true)
            .CreateLogger();

        logger.Information("{Entry}", JsonSerializer.Serialize(entry, JsonOptions));
    }

    internal static IReadOnlyList<SyncLogRun> ReadTail(string directory, SyncLogOrigin origin, int count, ILogger? logger = null)
    {
        var files = EnumerateFiles(directory)
            .OrderBy(static file => Path.GetExtension(file) == ".jsonl")
            .ThenBy(Path.GetFileName, StringComparer.Ordinal);
        var tail = new Queue<SyncLogRun>(count);

        foreach (var file in files)
        {
            var legacy = Path.GetExtension(file).Equals(".txt", StringComparison.OrdinalIgnoreCase);

            try
            {
                foreach (var line in File.ReadLines(file))
                {
                    var run = legacy ? LegacySyncLog.Parse(line) : Parse(line);
                    if (run is null || run.Origin != origin)
                    {
                        continue;
                    }

                    tail.Enqueue(run);
                    if (tail.Count > count)
                    {
                        tail.Dequeue();
                    }
                }
            }
            catch (IOException exception)
            {
                logger?.SyncLogFileUnreadable(exception, file);
            }
        }

        return tail.Reverse().ToList();
    }

    private static SyncLogRun? Parse(string line)
    {
        try
        {
            return JsonSerializer.Deserialize<JournalEntry>(line, JsonOptions) is { Version: SchemaVersion } entry
                ? entry.Run
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record JournalEntry(int Version, SyncLogRun Run);
}

internal sealed record SyncLogRun(
    DateTimeOffset Timestamp,
    SyncLogOrigin Origin,
    string? Name,
    int SuccessCount,
    int ErrorCount,
    int MismatchCount,
    SyncVerifyState Verify,
    bool Cancelled)
{
    [JsonIgnore]
    public bool HasErrors => ErrorCount > 0 || MismatchCount > 0 || Verify == SyncVerifyState.Interrupted || Cancelled;
}
