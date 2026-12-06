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
            throw new McpException(LocalizationSource.Instance.Get("Mcp.Guards.FolderRequired"));
        }

        if (UncPath.IsIncompleteUnc(path))
        {
            throw new McpException(LocalizationSource.Instance.Get("Mcp.Guards.UncIncomplete"));
        }

        string full;

        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or SecurityException)
        {
            throw new McpException(LocalizationSource.Instance.Format("Mcp.Guards.PathInvalid", path, exception.Message));
        }

        if (!Directory.Exists(full))
        {
            throw new McpException(LocalizationSource.Instance.Format("Mcp.Guards.DirNotFound", path));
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
            throw new McpException(LocalizationSource.Instance.Get("Mcp.Guards.BothDirsRequired"));
        }

        if (UncPath.IsIncompleteUnc(left) || UncPath.IsIncompleteUnc(right))
        {
            throw new McpException(LocalizationSource.Instance.Get("Mcp.Guards.UncIncomplete"));
        }

        if (SyncRoots.Refusal(left, right) is { } refusal)
        {
            throw new McpException(refusal);
        }

        if (SyncProfile.SourceMissing(left, right, mode))
        {
            throw new McpException(LocalizationSource.Instance.Get("Mcp.Guards.SourceMissing"));
        }
    }

    public static void RequireMutations(McpPreferences preferences, ILogger logger, string tool)
    {
        if (preferences.AllowMutations)
        {
            return;
        }

        logger.McpToolRejected(tool, LogLocalization.Get("Log.Mcp.MutationsBlocked"));
        throw new McpException(LocalizationSource.Instance.Get("Mcp.Guards.MutationsBlocked"));
    }
}
