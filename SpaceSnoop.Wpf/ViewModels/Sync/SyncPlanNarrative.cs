namespace SpaceSnoop.Wpf.ViewModels.Sync;

internal static partial class SyncPlanNarrative
{
    internal static NewerSide CombineNewer(NewerSide freshness, bool gitInSync, int gitNewerSign)
    {
        if (gitInSync)
        {
            return NewerSide.Tie;
        }

        return gitNewerSign switch
        {
            < 0 => NewerSide.Left,
            > 0 => NewerSide.Right,
            _ => freshness,
        };
    }

    internal static (Dictionary<ComparisonStatus, int> Files, Dictionary<ComparisonStatus, int> Dirs) CountRemaining(
        DirectoryComparison root,
        IReadOnlyDictionary<object, SyncOutcome> outcomes)
    {
        var files = NewZeroStats();
        var dirs = NewZeroStats();
        WalkRemaining(root, outcomes, files, dirs);
        return (files, dirs);
    }

    internal static List<ConfirmLine> BuildPlanLines(
        PlannedActions planned,
        string? direction,
        IReadOnlyList<PlanReceiver> receivers,
        bool bothWays = false,
        bool permanentNetwork = false)
    {
        var lines = new List<ConfirmLine>();

        if (direction is not null)
        {
            lines.Add(new ConfirmTextLine(LocalizationSource.Instance.Format("Sync.Plan.DirectionLine", direction)));
            lines.Add(new ConfirmGapLine());
        }

        if (planned.Total == 0)
        {
            lines.Add(new ConfirmTextLine(LocalizationSource.Instance.Get("Sync.Plan.NoChanges")));
            return lines;
        }

        if (planned.Copies > 0)
        {
            lines.Add(
                new ConfirmMetricLine(
                    LocalizationSource.Instance.Get("Sync.Plan.CopyFiles"),
                    $"{planned.Copies:N0}",
                    SizeFormatter.Format(planned.CopyBytes)));

            if (planned.ModifiedCopies > 0)
            {
                lines.Add(
                    new ConfirmMetricLine(
                        LocalizationSource.Instance.Get("Sync.Plan.CopyNew"),
                        $"{planned.NewCopies:N0}",
                        SizeFormatter.Format(planned.NewCopyBytes),
                        ConfirmMetricTone.Sub));

                lines.Add(
                    new ConfirmMetricLine(
                        LocalizationSource.Instance.Get("Sync.Plan.CopyModified"),
                        $"{planned.ModifiedCopies:N0}",
                        SizeFormatter.Format(planned.ModifiedCopyBytes),
                        ConfirmMetricTone.Sub));
            }
        }

        if (planned.DirCopies > 0)
        {
            lines.Add(new ConfirmMetricLine(LocalizationSource.Instance.Get("Sync.Plan.CreateDirs"), $"{planned.DirCopies:N0}", string.Empty));
        }

        if (planned.Deletes > 0)
        {
            lines.Add(
                new ConfirmMetricLine(
                    LocalizationSource.Instance.Get(permanentNetwork ? "Sync.Plan.DeleteFilesPerm" : "Sync.Plan.DeleteFilesBin"),
                    $"{planned.Deletes:N0}",
                    SizeFormatter.Format(planned.DeleteFileBytes),
                    ConfirmMetricTone.Danger));
        }

        if (planned.DirDeletes > 0)
        {
            lines.Add(
                new ConfirmMetricLine(
                    LocalizationSource.Instance.Get("Sync.Plan.DeleteDirs"),
                    $"{planned.DirDeletes:N0}",
                    SizeFormatter.Format(planned.DeleteDirBytes),
                    ConfirmMetricTone.Danger));

            var whole = DescribeWholeDirs(planned.DirDeletes, permanentNetwork);

            lines.Add(
                new ConfirmTextLine(
                    planned.Deletes > 0
                        ? LocalizationSource.Instance.Format("Sync.Plan.DeleteDirsNote", whole, planned.Deletes.ToString("N0"))
                        : $"{whole}.",
                    ConfirmTextTone.Muted));
        }

        var space = DescribeReceivers(receivers, bothWays);

        if (space.Count > 0)
        {
            lines.Add(new ConfirmGapLine());
            lines.AddRange(space);
        }

        if (planned.DeleteBytes > 0)
        {
            lines.Add(new ConfirmGapLine());
            lines.Add(
                new ConfirmTextLine(
                    LocalizationSource.Instance.Get(permanentNetwork ? "Sync.Plan.DeletePermNote" : "Sync.Plan.DeleteBinNote"),
                    ConfirmTextTone.Muted));
        }

        return lines;
    }

    private static string DescribeWholeDirs(int count, bool permanentNetwork)
    {
        if (permanentNetwork)
        {
            return LocalizationSource.Instance.Get(count == 1 ? "Sync.Plan.WholeDirPermOne" : "Sync.Plan.WholeDirPermMany");
        }

        return LocalizationSource.Instance.Get(count == 1 ? "Sync.Plan.WholeDirBinOne" : "Sync.Plan.WholeDirBinMany");
    }

    internal static string DescribePlanVolume(PlannedActions planned, bool permanentNetwork = false)
    {
        var parts = new List<string>();

        if (planned.CopyBytes > 0)
        {
            parts.Add(LocalizationSource.Instance.Format("Sync.Plan.VolumeCopy", SizeFormatter.Format(planned.CopyBytes)));
        }

        if (planned.DeleteBytes > 0)
        {
            parts.Add(LocalizationSource.Instance.Format(
                permanentNetwork ? "Sync.Plan.VolumeDeletePerm" : "Sync.Plan.VolumeDeleteBin",
                SizeFormatter.Format(planned.DeleteBytes)));
        }

        return parts.Count > 0
            ? string.Join(" · ", parts)
            : LocalizationSource.Instance.Format("Sync.Plan.VolumeFallback", planned.Total.ToString("N0"));
    }

    internal static SyncVerifyState ResolveVerify(bool requested, SyncReport report)
    {
        if (!requested)
        {
            return SyncVerifyState.None;
        }

        return report.Verified ? SyncVerifyState.Completed : SyncVerifyState.Interrupted;
    }

    internal static string DescribeVerify(SyncVerifyState state, int mismatches)
    {
        return state switch
        {
            SyncVerifyState.Completed => LocalizationSource.Instance.Format("Sync.Plan.VerifyCompleted", mismatches.ToString("N0")),
            SyncVerifyState.Interrupted => LocalizationSource.Instance.Format("Sync.Plan.VerifyInterrupted", mismatches.ToString("N0")),
            _ => string.Empty,
        };
    }

    internal static string? DescribeDeletionRecency(ComparisonResult result)
    {
        var (_, newest) = SyncFreshness.DeletionRecency(result.Root);

        return newest is { } when
            ? LocalizationSource.Instance.Format("Sync.Plan.DeletionRecency", SyncGitViewModel.FormatStamp(when), SyncGitViewModel.FormatAge(when))
            : null;
    }

    internal static string? DescribeIncomplete(ComparisonResult result)
    {
        var paths = result.IncompleteDirectories();

        if (paths.Count == 0)
        {
            return null;
        }

        var tail = paths.Count > 1
            ? LocalizationSource.Instance.Format("Sync.Plan.IncompleteAndMore", LocalizationSource.Instance.PluralFormat(paths.Count - 1, "Sync.Plan.IncompletePlural"))
            : string.Empty;

        return LocalizationSource.Instance.Format("Sync.Plan.Incomplete", paths[0], tail);
    }

    internal static string DescribeSkippedLinks(IReadOnlyList<string> paths)
    {
        var tail = paths.Count > 1
            ? LocalizationSource.Instance.Format("Sync.Plan.IncompleteAndMore", LocalizationSource.Instance.PluralFormat(paths.Count - 1, "Sync.Plan.LinksPlural"))
            : string.Empty;

        return LocalizationSource.Instance.Format("Sync.Plan.LinksSkipped", paths[0], tail);
    }

    internal static List<PlanReceiver> BuildReceivers(ComparisonResult? result, PlannedActions planned, (long? Left, long? Right) free)
    {
        if (result is null)
        {
            return [];
        }

        var receivers = new List<PlanReceiver>();

        if (planned.RequiredLeftBytes > 0)
        {
            receivers.Add(new(result.LeftPath, planned.RequiredLeftBytes, free.Left));
        }

        if (planned.RequiredRightBytes > 0)
        {
            receivers.Add(new(result.RightPath, planned.RequiredRightBytes, free.Right));
        }

        return receivers;
    }

    internal static Dictionary<ComparisonStatus, int> NewZeroStats()
    {
        var stats = new Dictionary<ComparisonStatus, int>();

        foreach (var status in Enum.GetValues<ComparisonStatus>())
        {
            stats[status] = 0;
        }

        return stats;
    }

    private static void WalkRemaining(
        DirectoryComparison dir,
        IReadOnlyDictionary<object, SyncOutcome> outcomes,
        Dictionary<ComparisonStatus, int> files,
        Dictionary<ComparisonStatus, int> dirs)
    {
        foreach (var file in dir.Files)
        {
            CountRemainingFile(file, outcomes, files);
        }

        foreach (var sub in dir.SubDirectories)
        {
            CountRemainingDirectory(sub, outcomes, dirs);
            WalkRemaining(sub, outcomes, files, dirs);
        }
    }

    private static void CountRemainingFile(
        FileComparison file,
        IReadOnlyDictionary<object, SyncOutcome> outcomes,
        Dictionary<ComparisonStatus, int> files)
    {
        if (outcomes.GetValueOrDefault(file) == SyncOutcome.Applied)
        {
            if (file.Action is not (SyncAction.DeleteLeft or SyncAction.DeleteRight))
            {
                files[ComparisonStatus.Identical]++;
            }

            return;
        }

        files[file.Status]++;
    }

    private static void CountRemainingDirectory(
        DirectoryComparison dir,
        IReadOnlyDictionary<object, SyncOutcome> outcomes,
        Dictionary<ComparisonStatus, int> dirs)
    {
        if (outcomes.GetValueOrDefault(dir) == SyncOutcome.Applied)
        {
            if (dir.Action is not (SyncAction.DeleteLeft or SyncAction.DeleteRight))
            {
                dirs[ComparisonStatus.Identical]++;
            }

            return;
        }

        dirs[dir.Status]++;
    }

    private static List<ConfirmLine> DescribeReceivers(IReadOnlyList<PlanReceiver> receivers, bool bothWays)
    {
        var lines = new List<ConfirmLine>();

        foreach (var receiver in receivers)
        {
            if (receiver.Required <= 0)
            {
                continue;
            }

            if (lines.Count > 0)
            {
                lines.Add(new ConfirmGapLine());
            }

            lines.Add(new ConfirmTextLine(LocalizationSource.Instance.Format("Sync.Plan.Receiver", receiver.Path), ConfirmTextTone.Muted));
            lines.Add(new ConfirmMetricLine(LocalizationSource.Instance.Get("Sync.Plan.Required"), string.Empty, $"≈{SizeFormatter.Format(receiver.Required)}"));

            if (receiver.Free is not { } free)
            {
                lines.Add(new ConfirmMetricLine(LocalizationSource.Instance.Get("Sync.Plan.Free"), string.Empty, LocalizationSource.Instance.Get("Sync.Plan.FreeUnknown")));
                continue;
            }

            var enough = free >= receiver.Required;

            lines.Add(
                new ConfirmMetricLine(
                    LocalizationSource.Instance.Get("Sync.Plan.Free"),
                    string.Empty,
                    SizeFormatter.Format(free),
                    enough ? ConfirmMetricTone.None : ConfirmMetricTone.Danger));

            if (!enough)
            {
                lines.Add(
                    new ConfirmTextLine(
                        LocalizationSource.Instance.Format("Sync.Plan.NotEnoughSpace", SizeFormatter.Format(receiver.Required - free)),
                        ConfirmTextTone.Danger));
            }
        }

        if (bothWays && lines.Count > 0 && receivers.Count(static receiver => receiver.Required > 0) == 1)
        {
            lines.Add(new ConfirmTextLine(LocalizationSource.Instance.Get("Sync.Plan.NoReverseCopy"), ConfirmTextTone.Muted));
        }

        return lines;
    }
}
