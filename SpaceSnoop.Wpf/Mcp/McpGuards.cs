using ModelContextProtocol;
using SpaceSnoop.Core.Export;
using System.IO;
using System.Security;

namespace SpaceSnoop.Wpf.Mcp;

internal static class McpGuards
{
    public static int ClampEntryLimit(int entryLimit)
    {
        return Math.Clamp(entryLimit, AppDefaults.McpEntryLimitMin, AppDefaults.McpEntryLimitMax);
    }

    public static int ClampDepth(int depth)
    {
        return Math.Clamp(depth, ScanExport.MinDepth, ScanExport.MaxDepth);
    }

    public static int ClampHistoryPoints(int points)
    {
        return Math.Clamp(points, AppDefaults.PerformanceHistoryPointsMin, AppDefaults.PerformanceHistoryPointsMax);
    }

    public static int ClampHistorySeconds(int seconds)
    {
        return Math.Clamp(seconds, 0, AppDefaults.PerformanceHistorySecondsMax);
    }

    public static string ValidateScanPath(string path, bool refuseLink)
    {
        if (path.Length == 0)
        {
            throw new McpException(Strings.English.Mcp_Guards_FolderRequired);
        }

        if (UncPath.IsIncompleteUnc(path))
        {
            throw new McpException(Strings.English.Mcp_Guards_UncIncomplete);
        }

        string full;

        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
        {
            throw new McpException(Strings.English.Format_Mcp_Guards_PathInvalid(path, exception.Message));
        }

        if (!Directory.Exists(full))
        {
            throw new McpException(Strings.English.Format_Mcp_Guards_DirNotFound(path));
        }

        if (refuseLink && DiskSpaceCalculator.DescribeRootRefusal(new(full)) is { } refusal)
        {
            throw new McpException(refusal);
        }

        return full;
    }

    public static void Validate(string left, string right, SyncMode mode)
    {
        if (left.Length == 0 || right.Length == 0)
        {
            throw new McpException(Strings.English.Mcp_Guards_BothDirsRequired);
        }

        if (UncPath.IsIncompleteUnc(left) || UncPath.IsIncompleteUnc(right))
        {
            throw new McpException(Strings.English.Mcp_Guards_UncIncomplete);
        }

        if (SyncRoots.Refusal(left, right) is { } refusal)
        {
            throw new McpException(refusal);
        }

        if (SyncProfile.SourceMissing(left, right, mode))
        {
            throw new McpException(Strings.English.Mcp_Guards_SourceMissing);
        }
    }

    public static void RequireMutations(McpPreferences preferences, ILogger logger, string tool)
    {
        if (preferences.AllowMutations)
        {
            return;
        }

        logger.McpToolRejected(tool, "mutations are disabled");
        throw new McpException(Strings.English.Mcp_Guards_MutationsBlocked);
    }
}
