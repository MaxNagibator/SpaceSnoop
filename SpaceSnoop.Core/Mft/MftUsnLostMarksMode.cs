using SpaceSnoop.Core.Domain;

namespace SpaceSnoop.Core.Mft;

public enum MftUsnLostMarksMode
{
    None = 0,
    Consume = 1,
    Peek = 2,
}

public readonly struct MftUsnLostMarksReceipt
{
    private readonly MftUsnLostMarksLedger? _ledger;
    private readonly WeakReference<ScanTreeStore>? _store;
    private readonly int _dirIndex;
    private readonly long _slotGeneration;
    private readonly long _watermark;

    public bool HasTarget => _ledger is not null;

    internal MftUsnLostMarksReceipt(MftUsnVolumeIndex index, int dirIndex, long slotGeneration, long watermark)
    {
        _ledger = index.LostMarksLedger;
        _store = new(index.Store);
        _dirIndex = dirIndex;
        _slotGeneration = slotGeneration;
        _watermark = watermark;
    }

    internal int Acknowledge()
    {
        return _ledger is null
            ? 0
            : _ledger.AcknowledgeForRoot(_dirIndex, _slotGeneration, _watermark);
    }

    internal bool MatchesDirectory(DirectorySpace directory)
    {
        return _store is not null
            && directory.DirIndex == _dirIndex
            && _store.TryGetTarget(out var store)
            && ReferenceEquals(directory.Store, store);
    }
}

internal sealed class MftUsnLostMarksLedger
{
    private const long DetachedSlotGeneration = 0;
    private const long InitialSlotGeneration = 1;

    private readonly Lock _lock = new();
    private readonly Dictionary<int, RootLostMarks> _pendingByRoot = new() { [0] = new() { SlotGeneration = InitialSlotGeneration } };
    private readonly Dictionary<int, long> _slotGenerations = [];
    private long _nextSlotGeneration = InitialSlotGeneration;

    public long GetSlotGeneration(int dirIndex)
    {
        if (dirIndex < 0)
        {
            return DetachedSlotGeneration;
        }

        lock (_lock)
        {
            return GetSlotGenerationLocked(dirIndex);
        }
    }

    public int ConsumeUnacknowledged(int dirIndex, long expectedSlotGeneration)
    {
        if (dirIndex < 0 || expectedSlotGeneration <= DetachedSlotGeneration)
        {
            return 0;
        }

        lock (_lock)
        {
            if (!_pendingByRoot.TryGetValue(dirIndex, out var entry)
                || entry.SlotGeneration != expectedSlotGeneration)
            {
                return 0;
            }

            var lost = (int)Math.Max(0, entry.TotalLost - entry.Acknowledged);

            if (lost > 0)
            {
                entry.Acknowledged = entry.TotalLost;
                _pendingByRoot[dirIndex] = entry;
            }

            return lost;
        }
    }

    internal void InvalidateSlotGeneration(int dirIndex)
    {
        if (dirIndex <= 0)
        {
            return;
        }

        lock (_lock)
        {
            InvalidateSlotGenerationLocked(dirIndex);
        }
    }

    internal void ReconcileProvisionalLoss(int dirIndex, long expectedSlotGeneration, int returnedCount)
    {
        if (dirIndex < 0 || expectedSlotGeneration <= DetachedSlotGeneration || returnedCount <= 0)
        {
            return;
        }

        lock (_lock)
        {
            if (_pendingByRoot.TryGetValue(dirIndex, out var entry)
                && entry.SlotGeneration == expectedSlotGeneration)
            {
                entry.TotalLost = Math.Max(entry.Acknowledged, entry.TotalLost - returnedCount);
                _pendingByRoot[dirIndex] = entry;
            }
        }
    }

    internal int PeekForRoot(int dirIndex, out long slotGeneration, out long watermark)
    {
        if (dirIndex < 0)
        {
            slotGeneration = DetachedSlotGeneration;
            watermark = 0;
            return 0;
        }

        lock (_lock)
        {
            slotGeneration = GetSlotGenerationLocked(dirIndex);

            if (slotGeneration <= DetachedSlotGeneration)
            {
                watermark = 0;
                return 0;
            }

            if (_pendingByRoot.TryGetValue(dirIndex, out var entry) && entry.SlotGeneration == slotGeneration)
            {
                watermark = entry.TotalLost;
                return (int)Math.Max(0, entry.TotalLost - entry.Acknowledged);
            }

            watermark = 0;
            return 0;
        }
    }

    internal int AcknowledgeForRoot(int dirIndex, long slotGeneration, long watermark)
    {
        if (dirIndex < 0 || slotGeneration <= DetachedSlotGeneration)
        {
            return 0;
        }

        lock (_lock)
        {
            if (GetSlotGenerationLocked(dirIndex) != slotGeneration)
            {
                return 0;
            }

            if (_pendingByRoot.TryGetValue(dirIndex, out var entry) && entry.SlotGeneration == slotGeneration)
            {
                var clamped = Math.Min(watermark, entry.TotalLost);

                if (clamped > entry.Acknowledged)
                {
                    var acknowledgedDelta = (int)(clamped - entry.Acknowledged);
                    entry.Acknowledged = clamped;
                    _pendingByRoot[dirIndex] = entry;
                    return acknowledgedDelta;
                }

                return 0;
            }

            _pendingByRoot[dirIndex] = new() { SlotGeneration = slotGeneration };
            return 0;
        }
    }

    internal int ConsumeForRoot(int dirIndex)
    {
        if (dirIndex < 0)
        {
            return 0;
        }

        lock (_lock)
        {
            var slotGeneration = GetSlotGenerationLocked(dirIndex);

            if (slotGeneration <= DetachedSlotGeneration)
            {
                return 0;
            }

            if (_pendingByRoot.TryGetValue(dirIndex, out var entry) && entry.SlotGeneration == slotGeneration)
            {
                var lost = (int)Math.Max(0, entry.TotalLost - entry.Acknowledged);
                entry.Acknowledged = entry.TotalLost;
                _pendingByRoot[dirIndex] = entry;
                return lost;
            }

            _pendingByRoot[dirIndex] = new() { SlotGeneration = slotGeneration };
            return 0;
        }
    }

    internal void RecordLostMarks(ScanTreeStore store, int startDirIndex, int count)
    {
        if (count <= 0)
        {
            return;
        }

        var maxSteps = store.DirectoryCount;

        lock (_lock)
        {
            if (_pendingByRoot.Count == 0)
            {
                return;
            }

            var cur = startDirIndex;

            for (var steps = 0; steps < maxSteps && cur >= 0; steps++)
            {
                if (_pendingByRoot.TryGetValue(cur, out var existing))
                {
                    var currentGen = GetSlotGenerationLocked(cur);

                    if (currentGen > DetachedSlotGeneration && existing.SlotGeneration == currentGen)
                    {
                        existing.TotalLost += count;
                        _pendingByRoot[cur] = existing;
                    }
                }

                if (cur == 0)
                {
                    break;
                }

                cur = store.GetDirectoryRef(cur).ParentIndex;
            }
        }
    }

    internal void InvalidateDetachedSubtrees(
        ScanTreeStore store,
        List<(int DirIndex, bool WasAttached)> detachedDirs,
        Func<int, bool> isReachableFromRoot)
    {
        Stack<int>? pending = null;

        lock (_lock)
        {
            for (var i = 0; i < detachedDirs.Count; i++)
            {
                var rootDirIndex = detachedDirs[i].DirIndex;

                if (rootDirIndex <= 0)
                {
                    continue;
                }

                InvalidateSlotGenerationLocked(rootDirIndex);

                var firstChild = store.GetDirectoryRef(rootDirIndex).FirstChildDir;

                if (firstChild < 0)
                {
                    continue;
                }

                pending ??= new();
                pending.Push(firstChild);

                while (pending.Count > 0)
                {
                    var cur = pending.Pop();
                    ref readonly var entry = ref store.GetDirectoryRef(cur);

                    if (entry.NextSiblingDir >= 0)
                    {
                        pending.Push(entry.NextSiblingDir);
                    }

                    if (entry.FirstChildDir >= 0)
                    {
                        pending.Push(entry.FirstChildDir);
                    }

                    if (cur > 0)
                    {
                        InvalidateSlotGenerationLocked(cur);
                    }
                }
            }

            if (_pendingByRoot.Count <= 1)
            {
                return;
            }

            List<int>? stale = null;

            foreach (var rootDirIndex in _pendingByRoot.Keys)
            {
                if (rootDirIndex == 0 || isReachableFromRoot(rootDirIndex))
                {
                    continue;
                }

                stale ??= [];
                stale.Add(rootDirIndex);
            }

            if (stale is not null)
            {
                for (var i = 0; i < stale.Count; i++)
                {
                    InvalidateSlotGenerationLocked(stale[i]);
                }
            }
        }
    }

    internal void AssignFreshSlotGeneration(int dirIndex)
    {
        if (dirIndex == 0)
        {
            return;
        }

        lock (_lock)
        {
            _pendingByRoot.Remove(dirIndex);
            _slotGenerations[dirIndex] = ++_nextSlotGeneration;
        }
    }

    internal void AssignDetachedSlotGeneration(int dirIndex)
    {
        if (dirIndex <= 0)
        {
            return;
        }

        lock (_lock)
        {
            _pendingByRoot.Remove(dirIndex);
            _slotGenerations[dirIndex] = DetachedSlotGeneration;
        }
    }

    internal void RestoreDetachedSubtreeGenerations(ScanTreeStore store, int rootDirIndex)
    {
        if (rootDirIndex <= 0)
        {
            return;
        }

        lock (_lock)
        {
            if (GetSlotGenerationLocked(rootDirIndex) > DetachedSlotGeneration)
            {
                return;
            }

            _pendingByRoot.Remove(rootDirIndex);
            _slotGenerations[rootDirIndex] = ++_nextSlotGeneration;

            var firstChild = store.GetDirectoryRef(rootDirIndex).FirstChildDir;

            if (firstChild < 0)
            {
                return;
            }

            var pending = new Stack<int>();
            pending.Push(firstChild);

            while (pending.Count > 0)
            {
                var cur = pending.Pop();
                ref readonly var entry = ref store.GetDirectoryRef(cur);

                if (entry.NextSiblingDir >= 0)
                {
                    pending.Push(entry.NextSiblingDir);
                }

                if (entry.IsDetached)
                {
                    continue;
                }

                if (cur > 0 && GetSlotGenerationLocked(cur) <= DetachedSlotGeneration)
                {
                    _pendingByRoot.Remove(cur);
                    _slotGenerations[cur] = ++_nextSlotGeneration;
                }

                if (entry.FirstChildDir >= 0)
                {
                    pending.Push(entry.FirstChildDir);
                }
            }
        }
    }

    internal void InvalidateSubtreeGenerations(ScanTreeStore store, int rootDirIndex)
    {
        if (rootDirIndex <= 0)
        {
            return;
        }

        lock (_lock)
        {
            if (GetSlotGenerationLocked(rootDirIndex) <= DetachedSlotGeneration)
            {
                return;
            }

            InvalidateSlotGenerationLocked(rootDirIndex);

            var firstChild = store.GetDirectoryRef(rootDirIndex).FirstChildDir;

            if (firstChild < 0)
            {
                return;
            }

            var pending = new Stack<int>();
            pending.Push(firstChild);

            while (pending.Count > 0)
            {
                var cur = pending.Pop();
                ref readonly var entry = ref store.GetDirectoryRef(cur);

                if (entry.NextSiblingDir >= 0)
                {
                    pending.Push(entry.NextSiblingDir);
                }

                if (cur > 0)
                {
                    InvalidateSlotGenerationLocked(cur);
                }

                if (entry.FirstChildDir >= 0)
                {
                    pending.Push(entry.FirstChildDir);
                }
            }
        }
    }

    private void InvalidateSlotGenerationLocked(int dirIndex)
    {
        _slotGenerations[dirIndex] = DetachedSlotGeneration;

        if (_pendingByRoot.TryGetValue(dirIndex, out var entry) && entry.TotalLost <= entry.Acknowledged)
        {
            _pendingByRoot.Remove(dirIndex);
        }
    }

    private long GetSlotGenerationLocked(int dirIndex)
    {
        if (dirIndex == 0)
        {
            return InitialSlotGeneration;
        }

        return _slotGenerations.TryGetValue(dirIndex, out var generation)
            ? generation
            : InitialSlotGeneration;
    }

    private struct RootLostMarks
    {
        public long SlotGeneration;
        public long TotalLost;
        public long Acknowledged;
    }
}
