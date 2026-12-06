using ModelContextProtocol.Server;
using System.ComponentModel;

namespace SpaceSnoop.Wpf.Mcp;

[McpServerToolType]
public sealed class SpaceSnoopDuplicateTools
{
    private SpaceSnoopDuplicateTools()
    {
    }

    [McpServerTool(Name = "find_duplicates")]
    [Description("Finds duplicate files in the tree currently open on the Scan page: files of matching size are compared byte-by-byte (hash collisions are never treated as duplicates). Does not delete or mark anything. Hard links and symlinks are listed in the group but do not free space, so reclaimableBytes counts only real copies. Fails if no scan is open: call scan_directory with show=true first.")]
    public static Task<string> FindDuplicatesAsync(
        McpBridge bridge,
        [Description("Files smaller than this threshold in bytes are ignored")]
        long minSize = 1,
        [Description("Maximum number of groups and files per group to return (largest by reclaimable space)")]
        int entryLimit = AppDefaults.McpEntryLimitDefault,
        CancellationToken cancellationToken = default)
    {
        return bridge.Scan.FindDuplicatesAsync(minSize, entryLimit, cancellationToken);
    }
}
