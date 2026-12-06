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
                LocalizationSource.Instance.Format("Mcp.State.PagePart", McpFormat.DescribePage(navigator.CurrentSectionKey)),
            ];

            if (scan.IsScanning)
            {
                parts.Add(LocalizationSource.Instance.Format("Mcp.State.ScanningPart", scan.SelectedDrive));
            }
            else if (scan.HasResult)
            {
                parts.Add(
                    LocalizationSource.Instance.Format(
                        "Mcp.State.OpenScanPart",
                        scan.ResultPath,
                        scan.ResultSizeText,
                        scan.ResultFileCountText));
            }

            if (scan.MarkedCount > 0)
            {
                parts.Add(LocalizationSource.Instance.Format("Mcp.State.MarkedPart", scan.MarkedCount));
            }

            if (sync.HasComparison)
            {
                var diffCount = sync.LeftOnlyCount + sync.RightOnlyCount + sync.ModifiedCount + sync.ConflictCount;
                parts.Add(LocalizationSource.Instance.Format("Mcp.State.ComparisonPart", sync.LeftPath, sync.RightPath, diffCount));
            }

            return LocalizationSource.Instance.Format("Mcp.State.Wrapper", string.Join("; ", parts));
        });
    }
}
