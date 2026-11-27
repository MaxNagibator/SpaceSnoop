namespace SpaceSnoop.Wpf.ViewModels.Scan;

internal static partial class ScanTreeEditor
{
    internal static (List<SpaceBase> Transferred, int Lost) TransferMarks(
        IEnumerable<ScanNodeViewModel> previousRoots,
        DirectorySpace fresh,
        bool marksPresent,
        int usnLostMarks = 0,
        MftUsnLostMarksReceipt usnReceipt = default,
        bool preserveExistingFreshMarks = false,
        IReadOnlySet<int>? excludedFreshDirIndices = null)
    {
        var transferred = new List<SpaceBase>();
        var lost = 0;

        var previousDirs = CollectPreviousDirectories(previousRoots, fresh, out var hasSameFresh);

        if (!hasSameFresh && !preserveExistingFreshMarks && MayHavePreExistingMarks(fresh, previousDirs, usnReceipt))
        {
            if (excludedFreshDirIndices is { Count: > 0 })
            {
                fresh.RestoreRecursiveExcluding(excludedFreshDirIndices);
            }
            else
            {
                fresh.RestoreRecursive();
            }
        }

        if (!marksPresent && usnLostMarks <= 0)
        {
            if (preserveExistingFreshMarks && fresh.HasMarkedSelfOrChild())
            {
                HashSet<SpaceBase>? existingSeen = null;
                CollectFreshMarked(fresh, transferred, ref existingSeen);
                transferred.RemoveAll(HasMarkedAncestor);
            }

            return (transferred, lost);
        }

        TransferLookups? lookups = null;
        HashSet<SpaceBase>? seenTransferred = null;
        var collectedFresh = false;
        var appliedUsnLostMarks = false;

        foreach (var previous in previousDirs)
        {
            if (ReferenceEquals(previous, fresh))
            {
                if (!appliedUsnLostMarks)
                {
                    appliedUsnLostMarks = true;
                    lost += usnLostMarks;
                }

                if (!collectedFresh)
                {
                    collectedFresh = true;

                    if (marksPresent)
                    {
                        CollectFreshMarked(fresh, transferred, ref seenTransferred);
                    }
                }

                continue;
            }

            if (!appliedUsnLostMarks && usnLostMarks > 0 && IsUsnMutatedPrevious(previous, fresh, usnReceipt))
            {
                appliedUsnLostMarks = true;
                lost += usnLostMarks;
            }

            if (!marksPresent)
            {
                continue;
            }

            lookups ??= new();
            var marked = new List<SpaceBase>();

            if (previous.IsDeleted)
            {
                marked.Add(previous);
            }
            else
            {
                CollectMarked(previous, marked);
            }

            foreach (var item in marked)
            {
                switch (FindCounterpart(previous, item, fresh, lookups))
                {
                    case null:
                        lost++;
                        break;

                    case { IsDeleted: false } counterpart:
                        counterpart.Delete();

                        if (counterpart.IsDeleted)
                        {
                            AddUniqueTransferred(counterpart, transferred, ref seenTransferred);
                        }

                        break;

                    case { IsDeleted: true } counterpart:
                        AddUniqueTransferred(counterpart, transferred, ref seenTransferred);
                        break;
                }
            }
        }

        if (!appliedUsnLostMarks && usnLostMarks > 0)
        {
            lost += usnLostMarks;
        }

        if (preserveExistingFreshMarks && !collectedFresh && fresh.HasMarkedSelfOrChild())
        {
            CollectFreshMarked(fresh, transferred, ref seenTransferred);
        }

        transferred.RemoveAll(HasMarkedAncestor);

        return (transferred, lost);
    }

    internal static bool HasRemainingAncestorOrSameOwnerInStore(IReadOnlyList<ScanNodeViewModel> roots, DirectorySpace target)
    {
        if (target.Store is not { } store || target.DirIndex < 0)
        {
            return false;
        }

        for (var i = 0; i < roots.Count; i++)
        {
            if (roots[i].Space is not DirectorySpace other
                || !ReferenceEquals(other.Store, store)
                || other.DirIndex < 0)
            {
                continue;
            }

            if (IsSameOrAncestorInStore(store, other.DirIndex, target.DirIndex))
            {
                return true;
            }
        }

        return false;
    }

    internal static HashSet<int> CollectRemainingDescendantDirIndicesInStore(IReadOnlyList<ScanNodeViewModel> roots, DirectorySpace target)
    {
        var descendants = new HashSet<int>();

        if (target.Store is not { } store || target.DirIndex < 0)
        {
            return descendants;
        }

        for (var i = 0; i < roots.Count; i++)
        {
            if (roots[i].Space is not DirectorySpace other
                || !ReferenceEquals(other.Store, store)
                || other.DirIndex < 0
                || other.DirIndex == target.DirIndex)
            {
                continue;
            }

            if (IsSameOrAncestorInStore(store, target.DirIndex, other.DirIndex))
            {
                descendants.Add(other.DirIndex);
            }
        }

        return descendants;
    }

    internal static void RestoreUnownedMarksInStore(IReadOnlyList<ScanNodeViewModel> remainingRoots, DirectorySpace target)
    {
        if (HasRemainingAncestorOrSameOwnerInStore(remainingRoots, target))
        {
            return;
        }

        target.RestoreRecursiveExcluding(CollectRemainingDescendantDirIndicesInStore(remainingRoots, target));
    }

    private static List<DirectorySpace> CollectPreviousDirectories(
        IEnumerable<ScanNodeViewModel> previousRoots,
        DirectorySpace fresh,
        out bool hasSameFresh)
    {
        var dirs = new List<DirectorySpace>();
        hasSameFresh = false;

        foreach (var root in previousRoots)
        {
            if (root.Space is not DirectorySpace previous)
            {
                continue;
            }

            dirs.Add(previous);

            if (ReferenceEquals(previous, fresh))
            {
                hasSameFresh = true;
            }
        }

        return dirs;
    }

    private static bool MayHavePreExistingMarks(
        DirectorySpace fresh,
        List<DirectorySpace> previousDirs,
        MftUsnLostMarksReceipt usnReceipt)
    {
        if (fresh.Store is null)
        {
            return false;
        }

        if (fresh.Store.UsnLostMarksLedger is not null || usnReceipt.HasTarget || fresh.DirIndex > 0)
        {
            return true;
        }

        for (var i = 0; i < previousDirs.Count; i++)
        {
            if (previousDirs[i].DirIndex > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void CollectFreshMarked(DirectorySpace fresh, List<SpaceBase> transferred, ref HashSet<SpaceBase>? seen)
    {
        if (fresh.IsDeleted)
        {
            AddUniqueTransferred(fresh, transferred, ref seen);
            return;
        }

        var freshMarked = new List<SpaceBase>();
        CollectMarked(fresh, freshMarked);

        foreach (var item in freshMarked)
        {
            AddUniqueTransferred(item, transferred, ref seen);
        }
    }

    private static bool IsSameOrAncestorInStore(ScanTreeStore store, int ancestorDirIndex, int descendantDirIndex)
    {
        var cur = descendantDirIndex;
        var maxSteps = store.DirectoryCount;

        for (var steps = 0; steps < maxSteps && cur >= 0; steps++)
        {
            if (cur == ancestorDirIndex)
            {
                return true;
            }

            if (cur == 0)
            {
                return false;
            }

            ref readonly var entry = ref store.GetDirectoryRef(cur);

            if (entry.IsDetached)
            {
                return false;
            }

            cur = entry.ParentIndex;
        }

        return false;
    }

    private static void AddUniqueTransferred(SpaceBase item, List<SpaceBase> transferred, ref HashSet<SpaceBase>? seen)
    {
        seen ??= new(ReferenceEqualityComparer.Instance);

        if (seen.Add(item))
        {
            transferred.Add(item);
        }
    }

    private static bool IsUsnMutatedPrevious(DirectorySpace previous, DirectorySpace fresh, MftUsnLostMarksReceipt usnReceipt)
    {
        if (usnReceipt.HasTarget)
        {
            return usnReceipt.MatchesDirectory(previous);
        }

        return previous.Store is not null
            && previous.DirIndex > 0
            && fresh.Store is not null
            && fresh.DirIndex == 0;
    }

    private static bool HasMarkedAncestor(SpaceBase space)
    {
        for (var parent = space.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent.IsDeleted)
            {
                return true;
            }
        }

        return false;
    }

    private static SpaceBase? FindCounterpart(
        DirectorySpace previousRoot,
        SpaceBase item,
        DirectorySpace fresh,
        TransferLookups lookups)
    {
        if (previousRoot.TryGetIdentity(out var prevRootId)
            && fresh.TryGetIdentity(out var freshRootId)
            && prevRootId != freshRootId)
        {
            return null;
        }

        var steps = new Stack<SpaceBase>();

        for (var current = item; current is not null && !ReferenceEquals(current, previousRoot); current = current.Parent)
        {
            steps.Push(current);
        }

        SpaceBase match = fresh;

        while (steps.TryPop(out var step))
        {
            if (match is not DirectorySpace dir || lookups.FindChild(dir, step) is not { } child)
            {
                return null;
            }

            match = child;
        }

        return match;
    }

    private sealed class TransferLookups
    {
        private readonly HashSet<DirectorySpace> _seenDirs = new(ReferenceEqualityComparer.Instance);
        private readonly HashSet<DirectorySpace> _seenFiles = new(ReferenceEqualityComparer.Instance);
        private Dictionary<DirectorySpace, ILookup<string, DirectorySpace>>? _dirLookups;
        private Dictionary<DirectorySpace, ILookup<string, int>>? _fileLookups;

        public SpaceBase? FindChild(DirectorySpace dir, SpaceBase step)
        {
            SpaceBase? candidate = step is DirectorySpace
                ? FindSubDirectory(dir, step.Name)
                : FindFile(dir, step.Name);

            return FilterByIdentity(step, candidate);
        }

        private static SpaceBase? FilterByIdentity(SpaceBase previous, SpaceBase? candidate)
        {
            if (candidate is null)
            {
                return null;
            }

            return TryGetIdentity(previous, out var prevId)
                && TryGetIdentity(candidate, out var freshId)
                && prevId != freshId
                ? null
                : candidate;
        }

        private static bool TryGetIdentity(SpaceBase item, out ulong identity)
        {
            switch (item)
            {
                case FileSpace file:
                    return file.TryGetIdentity(out identity);

                case DirectorySpace dir:
                    return dir.TryGetIdentity(out identity);

                default:
                    identity = 0;
                    return false;
            }
        }

        private DirectorySpace? FindSubDirectory(DirectorySpace dir, string stepName)
        {
            var subs = dir.SubDirectoriesArray;

            if (subs.Length == 0)
            {
                return null;
            }

            if (subs.Length > 16 && !_seenDirs.Add(dir))
            {
                return FindSubDirectoryIndexed(dir, stepName);
            }

            DirectorySpace? firstInsensitive = null;

            for (var i = 0; i < subs.Length; i++)
            {
                var sub = subs[i];

                if (sub.NameEquals(stepName, StringComparison.Ordinal))
                {
                    return sub;
                }

                if (firstInsensitive is null && sub.NameEquals(stepName, StringComparison.OrdinalIgnoreCase))
                {
                    firstInsensitive = sub;
                }
            }

            return firstInsensitive is not null && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? firstInsensitive
                : null;
        }

        private DirectorySpace? FindSubDirectoryIndexed(DirectorySpace dir, string stepName)
        {
            _dirLookups ??= new(ReferenceEqualityComparer.Instance);

            if (!_dirLookups.TryGetValue(dir, out var lookup))
            {
                lookup = dir.SubDirectoriesArray.ToLookup(static sub => sub.Name, StringComparer.OrdinalIgnoreCase);
                _dirLookups[dir] = lookup;
            }

            DirectorySpace? firstInsensitive = null;

            foreach (var sub in lookup[stepName])
            {
                if (sub.NameEquals(stepName, StringComparison.Ordinal))
                {
                    return sub;
                }

                firstInsensitive ??= sub;
            }

            return firstInsensitive is not null && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? firstInsensitive
                : null;
        }

        private FileSpace? FindFile(DirectorySpace dir, string stepName)
        {
            var files = dir.FileEntries;

            if (files.Length == 0)
            {
                return null;
            }

            if (files.Length > 16 && !_seenFiles.Add(dir))
            {
                return FindFileIndexed(dir, stepName);
            }

            var firstInsensitive = -1;

            for (var i = 0; i < files.Length; i++)
            {
                if (dir.FileNameEquals(i, stepName, StringComparison.Ordinal))
                {
                    return dir.GetFile(i);
                }

                if (firstInsensitive < 0 && dir.FileNameEquals(i, stepName, StringComparison.OrdinalIgnoreCase))
                {
                    firstInsensitive = i;
                }
            }

            return firstInsensitive >= 0 && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? dir.GetFile(firstInsensitive)
                : null;
        }

        private FileSpace? FindFileIndexed(DirectorySpace dir, string stepName)
        {
            _fileLookups ??= new(ReferenceEqualityComparer.Instance);

            if (!_fileLookups.TryGetValue(dir, out var lookup))
            {
                lookup = Enumerable.Range(0, dir.FileCount).ToLookup(dir.GetFileName, StringComparer.OrdinalIgnoreCase);
                _fileLookups[dir] = lookup;
            }

            var firstInsensitive = -1;

            foreach (var index in lookup[stepName])
            {
                if (dir.FileNameEquals(index, stepName, StringComparison.Ordinal))
                {
                    return dir.GetFile(index);
                }

                if (firstInsensitive < 0)
                {
                    firstInsensitive = index;
                }
            }

            return firstInsensitive >= 0 && !PathCase.IsCaseSensitive(dir.AbsolutePath)
                ? dir.GetFile(firstInsensitive)
                : null;
        }
    }
}
