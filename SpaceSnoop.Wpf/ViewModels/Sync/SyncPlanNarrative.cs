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
            lines.Add(new ConfirmTextLine(Strings.Format_Sync_Plan_DirectionLine(direction)));
            lines.Add(new ConfirmGapLine());
        }

        if (planned.Total == 0)
        {
            lines.Add(new ConfirmTextLine(Strings.Sync_Plan_NoChanges));
            return lines;
        }

        if (planned.Copies > 0)
        {
            lines.Add(
                new ConfirmMetricLine(
                    Strings.Sync_Plan_CopyFiles,
                    $"{planned.Copies:N0}",
                    SizeFormatter.Format(planned.CopyBytes)));

            if (planned.ModifiedCopies > 0)
            {
                lines.Add(
                    new ConfirmMetricLine(
                        Strings.Sync_Plan_CopyNew,
                        $"{planned.NewCopies:N0}",
                        SizeFormatter.Format(planned.NewCopyBytes),
                        ConfirmMetricTone.Sub));

                lines.Add(
                    new ConfirmMetricLine(
                        Strings.Sync_Plan_CopyModified,
                        $"{planned.ModifiedCopies:N0}",
                        SizeFormatter.Format(planned.ModifiedCopyBytes),
                        ConfirmMetricTone.Sub));
            }
        }

        if (planned.DirCopies > 0)
        {
            lines.Add(new ConfirmMetricLine(Strings.Sync_Plan_CreateDirs, $"{planned.DirCopies:N0}", string.Empty));
        }

        if (planned.Deletes > 0)
        {
            lines.Add(
                new ConfirmMetricLine(
                    permanentNetwork ? Strings.Sync_Plan_DeleteFilesPerm : Strings.Sync_Plan_DeleteFilesBin,
                    $"{planned.Deletes:N0}",
                    SizeFormatter.Format(planned.DeleteFileBytes),
                    ConfirmMetricTone.Danger));
        }

        if (planned.DirDeletes > 0)
        {
            lines.Add(
                new ConfirmMetricLine(
                    Strings.Sync_Plan_DeleteDirs,
                    $"{planned.DirDeletes:N0}",
                    SizeFormatter.Format(planned.DeleteDirBytes),
                    ConfirmMetricTone.Danger));

            var whole = DescribeWholeDirs(planned.DirDeletes, permanentNetwork);

            lines.Add(
                new ConfirmTextLine(
                    planned.Deletes > 0
                        ? Strings.Format_Sync_Plan_DeleteDirsNote(whole, planned.Deletes.ToString("N0"))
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
                    permanentNetwork
                        ? Strings.Sync_Plan_DeletePermNote
                        : Strings.Sync_Plan_DeleteBinNote,
                    ConfirmTextTone.Muted));
        }

        return lines;
    }

    private static string DescribeWholeDirs(int count, bool permanentNetwork)
    {
        if (permanentNetwork)
        {
            return count == 1
                ? Strings.Sync_Plan_WholeDirPermOne
                : Strings.Sync_Plan_WholeDirPermMany;
        }

        return count == 1
            ? Strings.Sync_Plan_WholeDirBinOne
            : Strings.Sync_Plan_WholeDirBinMany;
    }

    internal static string DescribePlanVolume(PlannedActions planned, bool permanentNetwork = false)
    {
        var parts = new List<string>();

        if (planned.CopyBytes > 0)
        {
            parts.Add(Strings.Format_Sync_Plan_VolumeCopy(SizeFormatter.Format(planned.CopyBytes)));
        }

        if (planned.DeleteBytes > 0)
        {
            parts.Add(permanentNetwork
                ? Strings.Format_Sync_Plan_VolumeDeletePerm(SizeFormatter.Format(planned.DeleteBytes))
                : Strings.Format_Sync_Plan_VolumeDeleteBin(SizeFormatter.Format(planned.DeleteBytes)));
        }

        return parts.Count > 0 ? string.Join(" · ", parts) : Strings.Format_Sync_Plan_ActionCount(planned.Total.ToString("N0"));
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
            SyncVerifyState.Completed => Strings.Format_Sync_Plan_VerifyCompleted(mismatches.ToString("N0")),
            SyncVerifyState.Interrupted => Strings.Format_Sync_Plan_VerifyInterrupted(mismatches.ToString("N0")),
            _ => string.Empty,
        };
    }

    internal static string? DescribeDeletionRecency(ComparisonResult result)
    {
        var (_, newest) = SyncFreshness.DeletionRecency(result.Root);

        return newest is { } when
            ? Strings.Format_Sync_Plan_DeletionRecency(SyncGitViewModel.FormatStamp(when), SyncGitViewModel.FormatAge(when))
            : null;
    }

    internal static string? DescribeIncomplete(ComparisonResult result)
    {
        var paths = result.IncompleteDirectories();

        if (paths.Count == 0)
        {
            return null;
        }

        var tail = paths.Count > 1 ? Strings.Format_Sync_Plan_IncompleteAndMore($"{paths.Count - 1} {Strings.Format_Perf_Dir(paths.Count - 1)}") : string.Empty;

        return Strings.Format_Sync_Plan_Incomplete(paths[0], tail);
    }

    internal static string DescribeSkippedLinks(IReadOnlyList<string> paths)
    {
        var tail = paths.Count > 1 ? Strings.Format_Sync_Plan_IncompleteAndMore(Strings.Format_Sync_Plan_LinkWord(paths.Count - 1)) : string.Empty;

        return Strings.Format_Sync_Plan_LinksSkipped(paths[0], tail);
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

            lines.Add(new ConfirmTextLine(Strings.Format_Sync_Plan_Receiver(receiver.Path), ConfirmTextTone.Muted));
            lines.Add(new ConfirmMetricLine(Strings.Sync_Plan_Required, string.Empty, $"≈{SizeFormatter.Format(receiver.Required)}"));

            if (receiver.Free is not { } free)
            {
                lines.Add(new ConfirmMetricLine(Strings.Sync_Plan_Free, string.Empty, Strings.Sync_Plan_FreeUnknown));
                continue;
            }

            var enough = free >= receiver.Required;

            lines.Add(
                new ConfirmMetricLine(
                    Strings.Sync_Plan_Free,
                    string.Empty,
                    SizeFormatter.Format(free),
                    enough ? ConfirmMetricTone.None : ConfirmMetricTone.Danger));

            if (!enough)
            {
                lines.Add(
                    new ConfirmTextLine(
                        Strings.Format_Sync_Plan_NotEnoughSpace(SizeFormatter.Format(receiver.Required - free)),
                        ConfirmTextTone.Danger));
            }
        }

        if (bothWays && lines.Count > 0 && receivers.Count(static receiver => receiver.Required > 0) == 1)
        {
            lines.Add(new ConfirmTextLine(Strings.Sync_Plan_NoReverseCopy, ConfirmTextTone.Muted));
        }

        return lines;
    }
}
