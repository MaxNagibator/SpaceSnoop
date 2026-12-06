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
                FileTypeConflict.LeftFileRightDirectory => LocalizationSource.Instance.Get("Sync.Node.ConflictLeftFileRightDir"),
                FileTypeConflict.LeftLinkRightObject => LocalizationSource.Instance.Get("Sync.Node.ConflictLeftLinkRightObj"),
                FileTypeConflict.RightLinkLeftObject => LocalizationSource.Instance.Get("Sync.Node.ConflictRightLinkLeftObj"),
                FileTypeConflict.CaseCollision => LocalizationSource.Instance.Get("Sync.Node.ConflictCase"),
                _ => LocalizationSource.Instance.Get("Sync.Node.ConflictLeftDirRightFile"),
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
            (true, true) => LocalizationSource.Instance.Format("Sync.Node.DiffSizeAndTime", FormatDelta(delta)),
            (true, false) => LocalizationSource.Instance.Get("Sync.Node.DiffSize"),
            (false, true) => LocalizationSource.Instance.Format("Sync.Node.DiffTime", FormatDelta(delta)),
            _ => string.Empty,
        };
    }

    internal static string FormatDelta(TimeSpan delta)
    {
        var d = delta.Duration();

        if (d.TotalSeconds < 60)
        {
            return LocalizationSource.Instance.Format("Sync.Node.DeltaSec", (int)Math.Round(d.TotalSeconds));
        }

        if (d.TotalMinutes < 60)
        {
            return LocalizationSource.Instance.Format("Sync.Node.DeltaMin", (int)Math.Round(d.TotalMinutes));
        }

        return LocalizationSource.Instance.Format("Sync.Node.DeltaHour", d.TotalHours.ToString("0.#", CoreLoc.CurrentCulture));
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
        return LocalizationSource.Instance.Get(action switch
        {
            SyncAction.CopyToRight => "Sync.Node.OneSidedDirToRight",
            SyncAction.CopyToLeft => "Sync.Node.OneSidedDirToLeft",
            SyncAction.DeleteLeft or SyncAction.DeleteRight => "Sync.Node.OneSidedDirDelete",
            _ => "Sync.Node.OneSidedDirSkip",
        });
    }

    internal static string SubtreeHint(SyncAction? action)
    {
        return LocalizationSource.Instance.Get(action switch
        {
            SyncAction.CopyToRight => "Sync.Node.SubtreeToRight",
            SyncAction.CopyToLeft => "Sync.Node.SubtreeToLeft",
            SyncAction.Skip => "Sync.Node.SubtreeSkip",
            SyncAction.DeleteLeft or SyncAction.DeleteRight => "Sync.Node.SubtreeDelete",
            _ => "Sync.Node.SubtreeMixed",
        });
    }

    internal static string FileActionHint(SyncAction action)
    {
        return LocalizationSource.Instance.Get(action switch
        {
            SyncAction.CopyToRight => "Sync.Node.ActionToRight",
            SyncAction.CopyToLeft => "Sync.Node.ActionToLeft",
            SyncAction.Skip => "Sync.Node.ActionSkip",
            SyncAction.DeleteLeft => "Sync.Node.ActionDeleteLeft",
            SyncAction.DeleteRight => "Sync.Node.ActionDeleteRight",
            _ => "Sync.Node.ActionUnset",
        });
    }
}
