using Serilog;
using System.IO;
using System.Text;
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
    public const string FileGlob = "sync-log*.txt";

    private const string NoErrorsRu = ", 0 ошибок";
    private const string NoMismatchesRu = ", 0 ошибок, расхождений: 0";
    private const string NoErrorsEn = ", 0 errors";
    private const string NoMismatchesEn = ", 0 errors, mismatches: 0";

    public static string FilePath => Path.Combine(AppStorage.DataDirectory, AppInfo.SyncLogFileName);

    public static IReadOnlyList<string> ReadTail(Func<string, bool> match, int count, ILogger? logger = null)
    {
        return ReadTail(AppStorage.DataDirectory, match, count, logger);
    }

    internal static void AppendSafe(SyncLogOrigin origin, string? name, SyncReport report, SyncVerifyState verify, ILogger logger)
    {
        try
        {
            Append(FilePath, FormatHeader(origin, name, report, verify, DateTime.Now), report);
        }
        catch (Exception exception)
        {
            logger.SyncLogWriteFailed(exception);
        }
    }

    internal static string FormatHeader(SyncLogOrigin origin, string? name, SyncReport report, SyncVerifyState verify, DateTime timestamp)
    {
        var scope = string.IsNullOrEmpty(name) ? string.Empty : $" [{name}]";
        var outcome = SyncPlanNarrative.DescribeVerify(verify, report.Mismatches.Count);
        var cancelled = report.Cancelled ? LocalizationSource.Instance.Get("SyncLog.CancelledSuffix") : string.Empty;
        return LocalizationSource.Instance.Format("SyncLog.Header", timestamp, Marker(origin), scope, report.SuccessCount, report.Errors.Count, outcome, cancelled);
    }

    internal static bool MatchesOrigin(string line, SyncLogOrigin origin)
    {
        if (origin == SyncLogOrigin.None || !line.StartsWith('['))
        {
            return false;
        }

        var start = line.IndexOf("] ", StringComparison.Ordinal);

        if (start < 0)
        {
            return false;
        }

        var head = line.AsSpan(start + 2);
        var (ruMarker, enMarker) = OriginMarkers(origin);
        var (ruMcp, enMcp) = OriginMarkers(SyncLogOrigin.Mcp);

        if (origin == SyncLogOrigin.Manual)
        {
            return (head.StartsWith(ruMarker, StringComparison.Ordinal) && !head.StartsWith(ruMcp, StringComparison.Ordinal))
                || (head.StartsWith(enMarker, StringComparison.Ordinal) && !head.StartsWith(enMcp, StringComparison.Ordinal));
        }

        return head.StartsWith(ruMarker, StringComparison.Ordinal) || head.StartsWith(enMarker, StringComparison.Ordinal);
    }

    internal static bool LineHasErrors(string line)
    {
        return !line.EndsWith(NoErrorsRu, StringComparison.Ordinal)
            && !line.EndsWith(NoMismatchesRu, StringComparison.Ordinal)
            && !line.EndsWith(NoErrorsEn, StringComparison.Ordinal)
            && !line.EndsWith(NoMismatchesEn, StringComparison.Ordinal);
    }

    internal static void Append(string filePath, string header, SyncReport report)
    {
        var builder = new StringBuilder();
        builder.AppendLine(header);

        using (var writer = new StringWriter(builder))
        {
            report.WriteDetails(writer);
        }

        using var logger = new LoggerConfiguration()
            .WriteTo.File(
                filePath,
                outputTemplate: "{Message:l}{NewLine}",
                fileSizeLimitBytes: AppDefaults.SyncLogFileSizeLimitBytes,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: AppDefaults.SyncLogRetainedFileCount)
            .CreateLogger();

        logger.Information("{Entry}", builder.ToString().TrimEnd());
    }

    internal static IReadOnlyList<string> ReadTail(string directory, Func<string, bool> match, int count, ILogger? logger = null)
    {
        var files = Directory
            .EnumerateFiles(directory, FileGlob)
            .OrderBy(Path.GetFileName, StringComparer.Ordinal);

        var tail = new Queue<string>(count);

        foreach (var file in files)
        {
            try
            {
                foreach (var line in File.ReadLines(file))
                {
                    if (!match(line))
                    {
                        continue;
                    }

                    tail.Enqueue(line);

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

    private static string Marker(SyncLogOrigin origin)
    {
        return origin switch
        {
            SyncLogOrigin.Scheduled => LocalizationSource.Instance.Get("SyncLog.Origin.Scheduled"),
            SyncLogOrigin.Overview => LocalizationSource.Instance.Get("SyncLog.Origin.Overview"),
            SyncLogOrigin.Mcp => LocalizationSource.Instance.Get("SyncLog.Origin.Mcp"),
            SyncLogOrigin.Manual => LocalizationSource.Instance.Get("SyncLog.Origin.Manual"),
            _ => string.Empty,
        };
    }

    private static (string Ru, string En) OriginMarkers(SyncLogOrigin origin)
    {
        return origin switch
        {
            SyncLogOrigin.Scheduled => ("Автосинхронизация", "Scheduled Sync"),
            SyncLogOrigin.Overview => ("Обзор", "Overview"),
            SyncLogOrigin.Mcp => ("Синхронизация (запуск агентом через MCP)", "Sync (started by agent via MCP)"),
            SyncLogOrigin.Manual => ("Синхронизация", "Sync"),
            _ => (string.Empty, string.Empty),
        };
    }
}
