using SpaceSnoop.Core.Export;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed class McpStateReader(IScanAutomation scan, ISyncAutomation sync, McpNavigator navigator)
{
    public McpScanState ReadScanState()
    {
        return new(
            scan.SelectedDrive,
            scan.ResultPath,
            scan.IsScanning,
            scan.HasResult,
            scan.ResultSizeText,
            scan.ResultFileCountText,
            scan.ResultDirCountText,
            scan.MarkedCount,
            Math.Round(scan.LastScanElapsed.TotalSeconds, 2),
            scan.ResultRateText);
    }

    public McpSyncState ReadSyncState()
    {
        return new(
            sync.LeftPath,
            sync.RightPath,
            sync.Mode,
            sync.Winner,
            sync.Mirror,
            sync.Exclusions,
            sync.IsBusy,
            sync.HasComparison,
            sync.PlanFreshness,
            new Dictionary<string, int>
            {
                ["Identical"] = sync.IdenticalCount,
                ["LeftOnly"] = sync.LeftOnlyCount,
                ["RightOnly"] = sync.RightOnlyCount,
                ["Modified"] = sync.ModifiedCount,
                ["Conflict"] = sync.ConflictCount,
            },
            [.. sync.IncompleteDirectories.Take(ComparisonExport.IncompletePathLimit)],
            [.. sync.SkippedLinks.Take(ComparisonExport.IncompletePathLimit)]);
    }

    public string DescribeContext()
    {
        return McpDispatch.Run(() =>
        {
            List<string> parts =
            [
                Strings.English.Format_Mcp_State_PagePart(McpFormat.DescribePage(navigator.CurrentSectionKey)),
            ];

            if (scan.IsScanning)
            {
                parts.Add(Strings.English.Format_Mcp_State_ScanningPart(scan.SelectedDrive));
            }
            else if (scan.HasResult)
            {
                parts.Add(
                    Strings.English.Format_Mcp_State_OpenScanPart(scan.ResultPath,
                        scan.ResultSizeText,
                        scan.ResultFileCountText));
            }

            if (scan.MarkedCount > 0)
            {
                parts.Add(Strings.English.Format_Mcp_State_MarkedPart(scan.MarkedCount));
            }

            if (sync.HasComparison)
            {
                var diffCount = sync.LeftOnlyCount + sync.RightOnlyCount + sync.ModifiedCount + sync.ConflictCount;
                parts.Add(Strings.English.Format_Mcp_State_ComparisonPart(sync.LeftPath, sync.RightPath, diffCount));
            }

            return Strings.English.Format_Mcp_State_Wrapper(string.Join("; ", parts));
        });
    }
}
