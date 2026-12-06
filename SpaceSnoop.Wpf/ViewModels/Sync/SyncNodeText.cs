using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

internal static class SyncNodeText
{
    internal static string DescribeDiff(FileComparison file)
    {
        if (file.TypeConflict != FileTypeConflict.None)
        {
            return file.TypeConflict switch
            {
                FileTypeConflict.LeftFileRightDirectory => Strings.Sync_Node_ConflictLeftFileRightDir,
                FileTypeConflict.LeftLinkRightObject => Strings.Sync_Node_ConflictLeftLinkRightObj,
                FileTypeConflict.RightLinkLeftObject => Strings.Sync_Node_ConflictRightLinkLeftObj,
                FileTypeConflict.CaseCollision => Strings.Sync_Node_ConflictCase,
                _ => Strings.Sync_Node_ConflictLeftDirRightFile,
            };
        }

        if (file.Status != ComparisonStatus.Modified)
        {
            return string.Empty;
        }

        var sizeDiffers = file.LeftSize != file.RightSize;
        var delta = file is { LeftModified: { } left, RightModified: { } right } ? (left - right).Duration() : TimeSpan.Zero;
        var timeDiffers = delta > DirectoryComparer.FatTimestampTolerance;

        return (sizeDiffers, timeDiffers) switch
        {
            (true, true) => Strings.Format_Sync_Node_DiffSizeAndTime(FormatDelta(delta)),
            (true, false) => Strings.Sync_Node_DiffSize,
            (false, true) => Strings.Format_Sync_Node_DiffTime(FormatDelta(delta)),
            _ => string.Empty,
        };
    }

    internal static string FormatDelta(TimeSpan delta)
    {
        var d = delta.Duration();

        if (d.TotalSeconds < 60)
        {
            return Strings.Format_Sync_Node_DeltaSec((int)Math.Round(d.TotalSeconds));
        }

        if (d.TotalMinutes < 60)
        {
            return Strings.Format_Sync_Node_DeltaMin((int)Math.Round(d.TotalMinutes));
        }

        return Strings.Format_Sync_Node_DeltaHour(d.TotalHours.ToString("0.#"));
    }

    internal static string FormatModified(DateTime? value)
    {
        return value is { } dt ? dt.ToString("yyyy-MM-dd HH:mm:ss") : string.Empty;
    }

    internal static PackIconLucideKind IconFor(SyncAction action)
    {
        return action switch
        {
            SyncAction.CopyToRight => PackIconLucideKind.ArrowRight,
            SyncAction.CopyToLeft => PackIconLucideKind.ArrowLeft,
            SyncAction.Skip => PackIconLucideKind.Ban,
            SyncAction.DeleteLeft or SyncAction.DeleteRight => PackIconLucideKind.Trash2,
            _ => PackIconLucideKind.Zap,
        };
    }

    internal static string OneSidedDirectoryHint(SyncAction action)
    {
        return action switch
        {
            SyncAction.CopyToRight => Strings.Sync_Node_OneSidedDirToRight,
            SyncAction.CopyToLeft => Strings.Sync_Node_OneSidedDirToLeft,
            SyncAction.DeleteLeft or SyncAction.DeleteRight => Strings.Sync_Node_OneSidedDirDelete,
            _ => Strings.Sync_Node_OneSidedDirSkip,
        };
    }

    internal static string SubtreeHint(SyncAction? action)
    {
        return action switch
        {
            SyncAction.CopyToRight => Strings.Sync_Node_SubtreeToRight,
            SyncAction.CopyToLeft => Strings.Sync_Node_SubtreeToLeft,
            SyncAction.Skip => Strings.Sync_Node_SubtreeSkip,
            SyncAction.DeleteLeft or SyncAction.DeleteRight => Strings.Sync_Node_SubtreeDelete,
            _ => Strings.Sync_Node_SubtreeMixed,
        };
    }

    internal static string FileActionHint(SyncAction action)
    {
        return action switch
        {
            SyncAction.CopyToRight => Strings.Sync_Node_ActionToRight,
            SyncAction.CopyToLeft => Strings.Sync_Node_ActionToLeft,
            SyncAction.Skip => Strings.Sync_Node_ActionSkip,
            SyncAction.DeleteLeft => Strings.Sync_Node_ActionDeleteLeft,
            SyncAction.DeleteRight => Strings.Sync_Node_ActionDeleteRight,
            _ => Strings.Sync_Node_ActionUnset,
        };
    }
}
