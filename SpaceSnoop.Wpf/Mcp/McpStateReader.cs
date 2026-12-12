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
                string.Format(System.Globalization.CultureInfo.InvariantCulture, "page \"{0}\"", McpFormat.DescribePage(navigator.CurrentSectionKey)),
            ];

            if (scan.IsScanning)
            {
                parts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "scanning {0}", scan.SelectedDrive));
            }
            else if (scan.HasResult)
            {
                parts.Add(
                    string.Format(System.Globalization.CultureInfo.InvariantCulture, "open scan {0} – {1}, files {2}", scan.ResultPath,
                        scan.ResultSizeText,
                        scan.ResultFileCountText));
            }

            if (scan.MarkedCount > 0)
            {
                parts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "marked for deletion {0}", scan.MarkedCount));
            }

            if (sync.HasComparison)
            {
                var diffCount = sync.LeftOnlyCount + sync.RightOnlyCount + sync.ModifiedCount + sync.ConflictCount;
                parts.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "open comparison {0} → {1}, differences {2}", sync.LeftPath, sync.RightPath, diffCount));
            }

            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "[SpaceSnoop window state: {0}. Informational note – do not reply to it.]", string.Join("; ", parts));
        });
    }
}
