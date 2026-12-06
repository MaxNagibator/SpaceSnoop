using System.Globalization;
using System.Text.RegularExpressions;

namespace SpaceSnoop.Wpf.Bootstrap.Storage;

internal static partial class LegacySyncLog
{
    internal const string FileGlob = "sync-log*.txt";

    // Russian markers are part of the format of sync logs already written to disk.
#pragma warning disable KSL005
    [GeneratedRegex(@"^\[(?<timestamp>[^\]]+)\] (?<origin>Автосинхронизация|Обзор|Синхронизация \(запуск агентом через MCP\)|Синхронизация)(?: \[(?<name>.*)\])?: (?<success>\d+) успешно, (?<errors>\d+) ошибок(?:, расхождений: (?<completed>[\d\s.,]+)|, проверка прервана \(расхождений к тому моменту: (?<interrupted>[\d\s.,]+)\))?(?<cancelled>, отменено)?$")]
#pragma warning restore KSL005
    private static partial Regex Header();

    internal static SyncLogRun? Parse(string line)
    {
        var match = Header().Match(line);
        if (!match.Success
            || !DateTimeOffset.TryParseExact(match.Groups["timestamp"].ValueSpan, "yyyy-MM-dd HH:mm:ss",
                CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var timestamp)
            || !int.TryParse(match.Groups["success"].ValueSpan, out var success)
            || !int.TryParse(match.Groups["errors"].ValueSpan, out var errors))
        {
            return null;
        }

        // These origin markers are stored in the same legacy format.
#pragma warning disable KSL005
        var origin = match.Groups["origin"].Value switch
        {
            "Автосинхронизация" => SyncLogOrigin.Scheduled,
            "Обзор" => SyncLogOrigin.Overview,
            "Синхронизация (запуск агентом через MCP)" => SyncLogOrigin.Mcp,
            _ => SyncLogOrigin.Manual,
        };
#pragma warning restore KSL005
        var completed = match.Groups["completed"];
        var interrupted = match.Groups["interrupted"];
        var verify = completed.Success ? SyncVerifyState.Completed
            : interrupted.Success ? SyncVerifyState.Interrupted : SyncVerifyState.None;
        var number = completed.Success ? completed.Value : interrupted.Value;
        var digits = new string(number.Where(char.IsAsciiDigit).ToArray());
        var mismatches = int.TryParse(digits, out var count) ? count : 0;
        return new(timestamp, origin, match.Groups["name"].Value, success, errors,
            mismatches, verify, match.Groups["cancelled"].Success);
    }
}
