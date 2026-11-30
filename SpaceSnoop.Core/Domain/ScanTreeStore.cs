using SpaceSnoop.Core.Mft;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace SpaceSnoop.Core.Domain;

internal sealed class ScanTreeStore
{
    public const int ChunkSize = 16_384;
    public const int DirChunkSize = 16_384;
    internal const int ChunkShift = 14;
    internal const int DirChunkShift = 14;
    internal const int MaxRegularChunks = 1 << (31 - ChunkShift);
    internal const int IdentityChunkSize = 8192;
    internal const int IdentityChunkShift = 13;
    private const int IdentityChunkMask = IdentityChunkSize - 1;
    private const int ChunkMask = ChunkSize - 1;
    private const int DirChunkMask = DirChunkSize - 1;
    private const int InitialDirFacadePruneThreshold = 4096;
    private const int MaxTreeDepth = 512;

    private static long s_nextSnapshotSequence;

    private readonly Lock _slabLock = new();
    private readonly Lock _facadeLock = new();
    private readonly int _maxRegularChunks;
    private FileEntry[][] _chunkTable = new FileEntry[64][];
    private int _chunkCount;
    private FileEntry[][] _largeTable = new FileEntry[16][];
    private int _largeCount;
    private DirectoryEntry[][] _dirChunks = new DirectoryEntry[16][];
    private int _dirChunkCount;
    private int _dirCount;
    private ulong[]?[]? _fileIdentities;
    private ulong[]?[]?[]? _largeFileIdentities;
    private ulong[]?[]? _dirIdentities;
    private Stack<int>? _freeDirSlots;
    private ConditionalWeakTable<DirectorySpace, Dictionary<int, FileSpace>>? _facades;
    private Dictionary<int, WeakReference<DirectorySpace>>? _dirFacades;
    private int _dirFacadePruneThreshold = InitialDirFacadePruneThreshold;
    private Dictionary<int, SpaceBase>? _syntheticParents;

    public NameTable Names { get; }

    public int DirectoryCount => Volatile.Read(ref _dirCount);

    public MftUsnLostMarksLedger? UsnLostMarksLedger { get; internal set; }

    public long SnapshotSequence { get; private set; }

    internal int RegularChunkCount => Volatile.Read(ref _chunkCount);

    internal int MaterializedDirectoryFacadeCount
    {
        get
        {
            lock (_facadeLock)
            {
                return _dirFacades?.Count ?? 0;
            }
        }
    }

    internal Lock FacadeLock => _facadeLock;

    public ScanTreeStore(int shardCount = 1, bool singleWriter = false)
        : this(shardCount, singleWriter, MaxRegularChunks, initialNameSlotsPerShard: 0)
    {
    }

    internal ScanTreeStore(int shardCount, bool singleWriter, int maxRegularChunks)
        : this(shardCount, singleWriter, maxRegularChunks, initialNameSlotsPerShard: 0)
    {
    }

    private ScanTreeStore(int shardCount, bool singleWriter, int maxRegularChunks, int initialNameSlotsPerShard)
    {
        Names = new(shardCount, singleWriter, initialNameSlotsPerShard);
        _maxRegularChunks = maxRegularChunks;
    }

    public ReadOnlySpan<FileEntry> GetSpan(int fileStart, int fileCount)
    {
        if (fileCount == 0)
        {
            return ReadOnlySpan<FileEntry>.Empty;
        }

        if (fileStart >= 0)
        {
            var chunkIndex = fileStart >>> ChunkShift;
            var offset = fileStart & ChunkMask;
            return Volatile.Read(ref _chunkTable)[chunkIndex].AsSpan(offset, fileCount);
        }

        var largeIndex = ~fileStart;
        return Volatile.Read(ref _largeTable)[largeIndex].AsSpan(0, fileCount);
    }

    public Span<FileEntry> GetWritableSpan(int fileStart, int fileCount)
    {
        if (fileCount == 0)
        {
            return Span<FileEntry>.Empty;
        }

        if (fileStart >= 0)
        {
            var chunkIndex = fileStart >>> ChunkShift;
            var offset = fileStart & ChunkMask;
            return Volatile.Read(ref _chunkTable)[chunkIndex].AsSpan(offset, fileCount);
        }

        var largeIndex = ~fileStart;
        return Volatile.Read(ref _largeTable)[largeIndex].AsSpan(0, fileCount);
    }

    public void PreallocateFileChunks(int chunkCount)
    {
        if (chunkCount <= 0)
        {
            return;
        }

        lock (_slabLock)
        {
            if (chunkCount > _maxRegularChunks)
            {
                throw new ArgumentOutOfRangeException(nameof(chunkCount));
            }

            if (chunkCount <= _chunkCount)
            {
                return;
            }

            if (chunkCount > _chunkTable.Length)
            {
                var nextCap = _chunkTable.Length;

                while (nextCap < chunkCount)
                {
                    nextCap *= 2;
                }

                var next = new FileEntry[nextCap][];
                Array.Copy(_chunkTable, next, _chunkCount);
                Volatile.Write(ref _chunkTable, next);
            }

            for (var i = _chunkCount; i < chunkCount; i++)
            {
                Volatile.Write(ref _chunkTable[i], new FileEntry[ChunkSize]);
            }

            _chunkCount = chunkCount;
        }
    }

    public bool TryAllocateChunk(out int chunkIndex, out FileEntry[]? chunk)
    {
        return TryAllocateChunk(ChunkSize, out chunkIndex, out chunk);
    }

    public bool TryAllocateChunk(int capacity, out int chunkIndex, out FileEntry[]? chunk)
    {
        if ((uint)(capacity - 1) >= ChunkSize)
        {
            throw new ArgumentOutOfRangeException(nameof(capacity));
        }

        lock (_slabLock)
        {
            if (_chunkCount >= _maxRegularChunks)
            {
                chunkIndex = -1;
                chunk = null;
                return false;
            }

            chunkIndex = _chunkCount;
            chunk = new FileEntry[capacity];

            if (chunkIndex == _chunkTable.Length)
            {
                var next = new FileEntry[_chunkTable.Length * 2][];
                Array.Copy(_chunkTable, next, _chunkTable.Length);
                Volatile.Write(ref _chunkTable, next);
            }

            Volatile.Write(ref _chunkTable[chunkIndex], chunk);
            _chunkCount = chunkIndex + 1;
            return true;
        }
    }

    public int AllocateLargeArray(int capacity, out FileEntry[] array)
    {
        array = new FileEntry[capacity];

        lock (_slabLock)
        {
            return RegisterLargeArrayLocked(array);
        }
    }

    public int WriteLarge(ReadOnlySpan<FileEntry> source)
    {
        var handle = AllocateLargeArray(source.Length, out var array);
        source.CopyTo(array);
        return handle;
    }

    public void AppendFile(ref int fileStart, ref int fileCount, in FileEntry entry)
    {
        lock (_slabLock)
        {
            if (fileStart < 0)
            {
                var largeIndex = ~fileStart;
                var existing = _largeTable[largeIndex];

                if (fileCount < existing.Length)
                {
                    existing[fileCount] = entry;
                    ClearLargeFileIdentitiesRangeLocked(largeIndex, fileCount, 1);
                    fileCount++;
                    return;
                }
            }

            var newCapacity = fileCount == 0 ? 4 : Math.Max(fileCount + 1, fileCount * 2);
            var target = new FileEntry[newCapacity];

            if (fileCount > 0)
            {
                GetSpan(fileStart, fileCount).CopyTo(target);
            }

            target[fileCount] = entry;

            if (fileStart < 0)
            {
                var largeIndex = ~fileStart;
                Volatile.Write(ref _largeTable[largeIndex], target);
                ClearLargeFileIdentitiesRangeLocked(largeIndex, fileCount, 1);
            }
            else
            {
                var oldStart = fileStart;
                fileStart = RegisterLargeArrayLocked(target);
                MigrateRegularFileIdentitiesToLargeLocked(oldStart, fileCount, ~fileStart);
            }

            fileCount++;
        }
    }

    public void AppendFiles(ref int fileStart, ref int fileCount, ReadOnlySpan<FileEntry> entries)
    {
        if (entries.IsEmpty)
        {
            return;
        }

        lock (_slabLock)
        {
            var required = fileCount + entries.Length;

            if (fileStart < 0)
            {
                var largeIndex = ~fileStart;
                var existing = _largeTable[largeIndex];

                if (required <= existing.Length)
                {
                    entries.CopyTo(existing.AsSpan(fileCount));
                    ClearLargeFileIdentitiesRangeLocked(largeIndex, fileCount, entries.Length);
                    fileCount = required;
                    return;
                }

                var newCapacity = Math.Max(required, existing.Length * 2);
                var target = new FileEntry[newCapacity];

                if (fileCount > 0)
                {
                    existing.AsSpan(0, fileCount).CopyTo(target);
                }

                entries.CopyTo(target.AsSpan(fileCount));
                Volatile.Write(ref _largeTable[largeIndex], target);
                ClearLargeFileIdentitiesRangeLocked(largeIndex, fileCount, entries.Length);
                fileCount = required;
                return;
            }

            var initialTarget = new FileEntry[required];

            if (fileCount > 0)
            {
                GetSpan(fileStart, fileCount).CopyTo(initialTarget);
            }

            entries.CopyTo(initialTarget.AsSpan(fileCount));
            var oldStart = fileStart;
            fileStart = RegisterLargeArrayLocked(initialTarget);
            MigrateRegularFileIdentitiesToLargeLocked(oldStart, fileCount, ~fileStart);
            fileCount = required;
        }
    }

    public FileSpace GetOrCreateFacade(DirectorySpace dir, int index)
    {
        lock (_facadeLock)
        {
            return GetOrCreateFacadeLocked(dir, index);
        }
    }

    public FileSpace GetOrCreateFacadeLocked(DirectorySpace dir, int index)
    {
        _facades ??= new();

        if (!_facades.TryGetValue(dir, out var map))
        {
            map = [];
            _facades.Add(dir, map);
        }

        if (!map.TryGetValue(index, out var facade))
        {
            facade = new(dir, index);
            map[index] = facade;
        }

        return facade;
    }

    public void RegisterFacade(DirectorySpace dir, int index, FileSpace existing)
    {
        lock (_facadeLock)
        {
            _facades ??= new();

            if (!_facades.TryGetValue(dir, out var map))
            {
                map = [];
                _facades.Add(dir, map);
            }

            map[index] = existing;
        }
    }

    public void EnsureDirectoryCapacity(int requiredCount)
    {
        if (requiredCount <= 0)
        {
            return;
        }

        var requiredChunks = (int)(((long)requiredCount + DirChunkMask) >> DirChunkShift);

        if (requiredChunks <= Volatile.Read(ref _dirChunkCount))
        {
            return;
        }

        lock (_facadeLock)
        {
            EnsureDirectoryCapacityLocked(requiredCount);
        }
    }

    public int AllocateDirectorySlot()
    {
        lock (_facadeLock)
        {
            int dirIndex;

            if (_freeDirSlots is { Count: > 0 })
            {
                dirIndex = _freeDirSlots.Pop();
            }
            else
            {
                dirIndex = _dirCount;
                var nextCount = dirIndex + 1;
                EnsureDirectoryCapacityLocked(nextCount);
                Volatile.Write(ref _dirCount, nextCount);
            }

            GetDirectoryRef(dirIndex) = new()
            {
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                TotalFileCount = -1,
                TotalDirCount = -1,
                State = SpaceState.Added,
            };
            SetDirectoryIdentity(dirIndex, 0);
            return dirIndex;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ref DirectoryEntry GetDirectoryRef(int dirIndex)
    {
        var chunkIndex = dirIndex >>> DirChunkShift;
        var offset = dirIndex & DirChunkMask;
        return ref Volatile.Read(ref _dirChunks)[chunkIndex][offset];
    }

    public DirectorySpace GetOrCreateDirectoryFacade(int dirIndex)
    {
        lock (_facadeLock)
        {
            return GetOrCreateDirectoryFacadeLocked(dirIndex);
        }
    }

    public DirectorySpace GetOrCreateDirectoryFacadeLocked(int dirIndex)
    {
        _dirFacades ??= new();

        if (_dirFacades.TryGetValue(dirIndex, out var weak) && weak.TryGetTarget(out var existing))
        {
            return existing;
        }

        var created = new DirectorySpace(this, dirIndex);

        if (weak is null)
        {
            _dirFacades[dirIndex] = new(created);

            if (_dirFacades.Count > _dirFacadePruneThreshold)
            {
                PruneDeadDirectoryFacadesLocked();
            }
        }
        else
        {
            weak.SetTarget(created);
        }

        return created;
    }

    public void SetSyntheticParent(int dirIndex, SpaceBase? parent)
    {
        lock (_facadeLock)
        {
            if (parent is not null)
            {
                if (_syntheticParents is null)
                {
                    var created = new Dictionary<int, SpaceBase> { [dirIndex] = parent };
                    Volatile.Write(ref _syntheticParents, created);
                    return;
                }

                _syntheticParents[dirIndex] = parent;
                return;
            }

            _syntheticParents?.Remove(dirIndex);
        }
    }

    public SpaceBase? GetSyntheticParent(int dirIndex)
    {
        if (Volatile.Read(ref _syntheticParents) is null)
        {
            return null;
        }

        lock (_facadeLock)
        {
            return GetSyntheticParentLocked(dirIndex);
        }
    }

    public void LinkChildDirectory(int parentIndex, int childIndex)
    {
        lock (_facadeLock)
        {
            LinkChildDirectoryLocked(parentIndex, childIndex);
        }
    }

    public bool UnlinkChildDirectory(int parentIndex, int childIndex)
    {
        lock (_facadeLock)
        {
            return UnlinkChildDirectoryLocked(parentIndex, childIndex);
        }
    }

    public bool RemoveDirectory(
        int parentIndex,
        DirectorySpace subDir,
        out long removedTotalSize,
        out int removedTotalFiles,
        out int removedTotalDirs)
    {
        lock (_facadeLock)
        {
            if (!subDir.IsAttachedToLocked(this, parentIndex) || !UnlinkChildDirectoryLocked(parentIndex, subDir.DirIndex))
            {
                removedTotalSize = 0;
                removedTotalFiles = 0;
                removedTotalDirs = 0;
                return false;
            }

            ref var subEntry = ref GetDirectoryRef(subDir.DirIndex);
            subEntry.SetDetached(true);
            removedTotalSize = subEntry.TotalSize;

            if (subEntry.TotalFileCount >= 0 && subEntry.TotalDirCount >= 0)
            {
                removedTotalFiles = subEntry.TotalFileCount;
                removedTotalDirs = subEntry.TotalDirCount;
            }
            else
            {
                ComputeSubtreeCountsLocked(subDir.DirIndex, out var computedFiles, out var computedDirs);
                removedTotalFiles = subEntry.TotalFileCount >= 0 ? subEntry.TotalFileCount : computedFiles;
                removedTotalDirs = subEntry.TotalDirCount >= 0 ? subEntry.TotalDirCount : computedDirs;
            }

            PropagateDirDeltaLocked(parentIndex, -removedTotalSize, -removedTotalFiles, -(removedTotalDirs + 1));
            return true;
        }
    }

    public bool RemoveFileAtDirectory(DirectorySpace dir, int dirIndex, FileSpace file, out long removedSize)
    {
        lock (_facadeLock)
        {
            ref var entry = ref GetDirectoryRef(dirIndex);

            if (!RemoveFileLocked(dir, entry.FileStart, ref entry.FileCount, file, out removedSize))
            {
                return false;
            }

            entry.Size -= removedSize;
            PropagateDirDeltaLocked(dirIndex, -removedSize, fileDelta: -1, dirDelta: 0);
            return true;
        }
    }

    public FileSpace AppendFileAtDirectory(DirectorySpace dir, int dirIndex, in FileEntry fileEntry)
    {
        lock (_facadeLock)
        {
            ref var dirEntry = ref GetDirectoryRef(dirIndex);
            var newIndex = dirEntry.FileCount;
            AppendFile(ref dirEntry.FileStart, ref dirEntry.FileCount, in fileEntry);
            dirEntry.Size += fileEntry.Size;
            PropagateDirDeltaLocked(dirIndex, fileEntry.Size, fileDelta: 1, dirDelta: 0);
            return GetOrCreateFacadeLocked(dir, newIndex);
        }
    }

    public void AppendFilesAtDirectory(int dirIndex, ReadOnlySpan<FileEntry> entries, long addedSize)
    {
        if (entries.IsEmpty)
        {
            return;
        }

        lock (_facadeLock)
        {
            ref var dirEntry = ref GetDirectoryRef(dirIndex);
            AppendFiles(ref dirEntry.FileStart, ref dirEntry.FileCount, entries);
            dirEntry.Size += addedSize;
            PropagateDirDeltaLocked(dirIndex, addedSize, fileDelta: entries.Length, dirDelta: 0);
        }
    }

    public void PropagateDirDelta(int startDirIndex, long sizeDelta, int fileDelta, int dirDelta)
    {
        lock (_facadeLock)
        {
            PropagateDirDeltaLocked(startDirIndex, sizeDelta, fileDelta, dirDelta);
        }
    }

    public void DeleteDirectorySubtree(int dirIndex)
    {
        lock (_facadeLock)
        {
            var stack = new Stack<int>();
            stack.Push(dirIndex);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                ref var entry = ref GetDirectoryRef(cur);

                if (entry.FileCount > 0)
                {
                    var files = GetWritableSpan(entry.FileStart, entry.FileCount);

                    for (var i = 0; i < files.Length; i++)
                    {
                        ref var file = ref files[i];

                        if (file.State != SpaceState.Deleted && file.State != SpaceState.Error)
                        {
                            file.State = SpaceState.Deleted;
                        }
                    }
                }

                for (var child = entry.FirstChildDir; child >= 0;)
                {
                    ref var childEntry = ref GetDirectoryRef(child);
                    var next = childEntry.NextSiblingDir;

                    if (childEntry.State != SpaceState.Deleted && childEntry.State != SpaceState.Error)
                    {
                        childEntry.State = SpaceState.Deleted;
                        stack.Push(child);
                    }

                    child = next;
                }
            }
        }
    }

    public void RestoreDirectorySubtree(int dirIndex)
    {
        lock (_facadeLock)
        {
            var stack = new Stack<int>();
            stack.Push(dirIndex);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                ref var entry = ref GetDirectoryRef(cur);
                var allDeleted = true;

                for (var child = entry.FirstChildDir; child >= 0;)
                {
                    ref readonly var childEntry = ref GetDirectoryRef(child);

                    if (!childEntry.IsDeleted)
                    {
                        allDeleted = false;
                        break;
                    }

                    child = childEntry.NextSiblingDir;
                }

                if (!allDeleted)
                {
                    continue;
                }

                var files = entry.FileCount > 0
                    ? GetWritableSpan(entry.FileStart, entry.FileCount)
                    : Span<FileEntry>.Empty;

                for (var i = 0; i < files.Length; i++)
                {
                    if (!files[i].IsDeleted)
                    {
                        allDeleted = false;
                        break;
                    }
                }

                if (!allDeleted)
                {
                    continue;
                }

                for (var i = 0; i < files.Length; i++)
                {
                    ref var file = ref files[i];

                    if (file.State == SpaceState.Deleted)
                    {
                        file.State = SpaceState.Added;
                    }
                }

                for (var child = entry.FirstChildDir; child >= 0;)
                {
                    ref var childEntry = ref GetDirectoryRef(child);

                    if (childEntry.State == SpaceState.Deleted)
                    {
                        childEntry.State = SpaceState.Added;
                    }

                    stack.Push(child);
                    child = childEntry.NextSiblingDir;
                }
            }
        }
    }

    public void RestoreDirectoryRecursive(int dirIndex)
    {
        lock (_facadeLock)
        {
            var stack = new Stack<int>();
            stack.Push(dirIndex);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                ref var entry = ref GetDirectoryRef(cur);

                if (entry.FileCount > 0)
                {
                    var files = GetWritableSpan(entry.FileStart, entry.FileCount);

                    for (var i = 0; i < files.Length; i++)
                    {
                        ref var file = ref files[i];

                        if (file.State == SpaceState.Deleted)
                        {
                            file.State = SpaceState.Added;
                        }
                    }
                }

                for (var child = entry.FirstChildDir; child >= 0;)
                {
                    ref var childEntry = ref GetDirectoryRef(child);

                    if (childEntry.State == SpaceState.Deleted)
                    {
                        childEntry.State = SpaceState.Added;
                    }

                    stack.Push(child);
                    child = childEntry.NextSiblingDir;
                }
            }
        }
    }

    public void RestoreDirectoryRecursiveExcluding(int dirIndex, IReadOnlySet<int> excludedDirIndices)
    {
        lock (_facadeLock)
        {
            if (dirIndex < 0 || dirIndex >= _dirCount || excludedDirIndices.Contains(dirIndex))
            {
                return;
            }

            ref var rootEntry = ref GetDirectoryRef(dirIndex);
            var wasRootDeleted = rootEntry.State == SpaceState.Deleted;

            if (wasRootDeleted)
            {
                var ancestor = rootEntry.ParentIndex;

                for (var depth = 0; depth < MaxTreeDepth && ancestor >= 0; depth++)
                {
                    if (excludedDirIndices.Contains(ancestor))
                    {
                        break;
                    }

                    ref var ancestorEntry = ref GetDirectoryRef(ancestor);

                    if (ancestorEntry.State == SpaceState.Deleted)
                    {
                        ancestorEntry.State = SpaceState.Added;
                    }

                    ancestor = ancestorEntry.ParentIndex;
                }
            }

            var stack = new Stack<int>();
            stack.Push(dirIndex);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                ref var entry = ref GetDirectoryRef(cur);

                if (entry.State == SpaceState.Deleted)
                {
                    entry.State = SpaceState.Added;
                }

                if (entry.FileCount > 0)
                {
                    var files = GetWritableSpan(entry.FileStart, entry.FileCount);

                    for (var i = 0; i < files.Length; i++)
                    {
                        ref var file = ref files[i];

                        if (file.State == SpaceState.Deleted)
                        {
                            file.State = SpaceState.Added;
                        }
                    }
                }

                for (var child = entry.FirstChildDir; child >= 0;)
                {
                    ref var childEntry = ref GetDirectoryRef(child);
                    var next = childEntry.NextSiblingDir;

                    if (!excludedDirIndices.Contains(child))
                    {
                        stack.Push(child);
                    }

                    child = next;
                }
            }
        }
    }

    public bool HasMarkedInSubtree(int dirIndex)
    {
        lock (_facadeLock)
        {
            return HasMarkedInSubtreeLocked(dirIndex);
        }
    }

    public void CollectMarkedInSubtree(int dirIndex, List<SpaceBase> destination)
    {
        lock (_facadeLock)
        {
            if (GetDirectoryRef(dirIndex).IsDeleted)
            {
                destination.Add(GetOrCreateDirectoryFacadeLocked(dirIndex));
                return;
            }

            var stack = new Stack<int>();
            stack.Push(dirIndex);

            while (stack.Count > 0)
            {
                var cur = stack.Pop();
                ref readonly var entry = ref GetDirectoryRef(cur);

                for (var child = entry.FirstChildDir; child >= 0;)
                {
                    ref readonly var childEntry = ref GetDirectoryRef(child);

                    if (childEntry.IsDeleted)
                    {
                        destination.Add(GetOrCreateDirectoryFacadeLocked(child));
                    }
                    else
                    {
                        stack.Push(child);
                    }

                    child = childEntry.NextSiblingDir;
                }

                if (entry.FileCount > 0)
                {
                    var files = GetSpan(entry.FileStart, entry.FileCount);
                    DirectorySpace? dirFacade = null;

                    for (var i = 0; i < files.Length; i++)
                    {
                        if (!files[i].IsDeleted)
                        {
                            continue;
                        }

                        dirFacade ??= GetOrCreateDirectoryFacadeLocked(cur);
                        destination.Add(GetOrCreateFacadeLocked(dirFacade, i));
                    }
                }
            }
        }
    }

    public bool HasAddedChildInDirectory(int dirIndex)
    {
        lock (_facadeLock)
        {
            ref readonly var entry = ref GetDirectoryRef(dirIndex);

            for (var child = entry.FirstChildDir; child >= 0;)
            {
                ref readonly var childEntry = ref GetDirectoryRef(child);

                if (childEntry.State == SpaceState.Added)
                {
                    return true;
                }

                child = childEntry.NextSiblingDir;
            }

            if (entry.FileCount > 0)
            {
                var files = GetSpan(entry.FileStart, entry.FileCount);

                for (var i = 0; i < files.Length; i++)
                {
                    if (files[i].State == SpaceState.Added)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
    }

    public bool HasMarkedChildInDirectory(int dirIndex)
    {
        lock (_facadeLock)
        {
            ref readonly var entry = ref GetDirectoryRef(dirIndex);

            if (entry.FileCount > 0)
            {
                var files = GetSpan(entry.FileStart, entry.FileCount);

                for (var i = 0; i < files.Length; i++)
                {
                    if (files[i].IsDeleted)
                    {
                        return true;
                    }
                }
            }

            for (var child = entry.FirstChildDir; child >= 0;)
            {
                if (HasMarkedInSubtreeLocked(child))
                {
                    return true;
                }

                child = GetDirectoryRef(child).NextSiblingDir;
            }

            return false;
        }
    }

    public bool RemoveFile(DirectorySpace dir, int fileStart, ref int fileCount, FileSpace file, out long removedSize)
    {
        lock (_facadeLock)
        {
            return RemoveFileLocked(dir, fileStart, ref fileCount, file, out removedSize);
        }
    }

    public void Freeze()
    {
        Names.Freeze();
    }

    internal void StampSnapshotSequence()
    {
        SnapshotSequence = Interlocked.Increment(ref s_nextSnapshotSequence);
    }

    internal int GetChunkLength(int chunkIndex)
    {
        return Volatile.Read(ref _chunkTable)[chunkIndex].Length;
    }

    internal void EnsureDirectoryIdentityCapacity(int requiredCount)
    {
        if (requiredCount <= 0)
        {
            return;
        }

        var requiredChunks = (int)(((long)requiredCount + IdentityChunkMask) >> IdentityChunkShift);

        lock (_slabLock)
        {
            EnsureDirectoryIdentityChunksLocked(requiredChunks);
        }
    }

    internal void PreallocateFileIdentityChunks(int regularFileChunkCount)
    {
        if (regularFileChunkCount <= 0)
        {
            return;
        }

        var requiredChunks = regularFileChunkCount * (ChunkSize / IdentityChunkSize);

        lock (_slabLock)
        {
            EnsureRegularFileIdentityChunksLocked(requiredChunks);
        }
    }

    internal void SetDirectoryIdentity(int dirIndex, ulong identity)
    {
        if (dirIndex < 0)
        {
            return;
        }

        var chunkIndex = dirIndex >>> IdentityChunkShift;
        var offset = dirIndex & IdentityChunkMask;
        var table = Volatile.Read(ref _dirIdentities);

        if (identity == 0)
        {
            if (table is not null && chunkIndex < table.Length && Volatile.Read(ref table[chunkIndex]) is { } zeroChunk)
            {
                zeroChunk[offset] = 0;
            }

            return;
        }

        if (table is not null && chunkIndex < table.Length && Volatile.Read(ref table[chunkIndex]) is { } existingChunk)
        {
            existingChunk[offset] = identity;
            return;
        }

        lock (_slabLock)
        {
            EnsureDirectoryIdentityChunksLocked(chunkIndex + 1);
            _dirIdentities![chunkIndex]![offset] = identity;
        }
    }

    internal ulong GetDirectoryIdentity(int dirIndex)
    {
        if (dirIndex < 0)
        {
            return 0;
        }

        var table = Volatile.Read(ref _dirIdentities);

        if (table is null)
        {
            return 0;
        }

        var chunkIndex = dirIndex >>> IdentityChunkShift;

        if (chunkIndex >= table.Length)
        {
            return 0;
        }

        var chunk = Volatile.Read(ref table[chunkIndex]);
        return chunk?[dirIndex & IdentityChunkMask] ?? 0;
    }

    internal void SetFileIdentity(int fileStart, int slotIndex, ulong identity)
    {
        if (slotIndex < 0)
        {
            return;
        }

        if (fileStart >= 0)
        {
            var linear = fileStart + slotIndex;
            var chunkIndex = linear >>> IdentityChunkShift;
            var offset = linear & IdentityChunkMask;
            var table = Volatile.Read(ref _fileIdentities);

            if (identity == 0)
            {
                if (table is not null && chunkIndex < table.Length && Volatile.Read(ref table[chunkIndex]) is { } zeroChunk)
                {
                    zeroChunk[offset] = 0;
                }

                return;
            }

            if (table is not null && chunkIndex < table.Length && Volatile.Read(ref table[chunkIndex]) is { } existingChunk)
            {
                existingChunk[offset] = identity;
                return;
            }

            lock (_slabLock)
            {
                EnsureRegularFileIdentityChunksLocked(chunkIndex + 1);
                _fileIdentities![chunkIndex]![offset] = identity;
            }

            return;
        }

        var largeIndex = ~fileStart;

        if (identity == 0)
        {
            ClearLargeFileIdentityIfPresent(largeIndex, slotIndex);
            return;
        }

        lock (_slabLock)
        {
            SetLargeFileIdentityLocked(largeIndex, slotIndex, identity);
        }
    }

    internal ulong GetFileIdentity(int fileStart, int slotIndex)
    {
        if (slotIndex < 0)
        {
            return 0;
        }

        if (fileStart >= 0)
        {
            var table = Volatile.Read(ref _fileIdentities);

            if (table is null)
            {
                return 0;
            }

            var linear = fileStart + slotIndex;
            var chunkIndex = linear >>> IdentityChunkShift;

            if (chunkIndex >= table.Length)
            {
                return 0;
            }

            var chunk = Volatile.Read(ref table[chunkIndex]);
            return chunk?[linear & IdentityChunkMask] ?? 0;
        }

        var largeIndex = ~fileStart;
        var largeTable = Volatile.Read(ref _largeFileIdentities);

        if (largeTable is null || largeIndex >= largeTable.Length)
        {
            return 0;
        }

        var chunks = Volatile.Read(ref largeTable[largeIndex]);

        if (chunks is null)
        {
            return 0;
        }

        var c = slotIndex >>> IdentityChunkShift;

        if (c >= chunks.Length)
        {
            return 0;
        }

        var largeChunk = Volatile.Read(ref chunks[c]);
        var off = slotIndex & IdentityChunkMask;
        return largeChunk is not null && off < largeChunk.Length ? largeChunk[off] : 0;
    }

    internal static ScanTreeStore CreateWithNameSlots(int shardCount, bool singleWriter, int initialNameSlotsPerShard)
    {
        return new(shardCount, singleWriter, MaxRegularChunks, initialNameSlotsPerShard);
    }

    internal SpaceBase? GetSyntheticParentLocked(int dirIndex)
    {
        return _syntheticParents is not null && _syntheticParents.TryGetValue(dirIndex, out var parent)
            ? parent
            : null;
    }

    internal int AllocateDirectoryRange(int count)
    {
        if (count <= 0)
        {
            return Volatile.Read(ref _dirCount);
        }

        lock (_facadeLock)
        {
            var start = _dirCount;
            var nextCount = start + count;
            EnsureDirectoryCapacityLocked(nextCount);
            Volatile.Write(ref _dirCount, nextCount);
            return start;
        }
    }

    internal void SetDirectoryCount(int count)
    {
        Volatile.Write(ref _dirCount, count);
    }

    internal int AppendFileAtDirectory(int dirIndex, in FileEntry fileEntry)
    {
        lock (_facadeLock)
        {
            ref var dirEntry = ref GetDirectoryRef(dirIndex);
            var newIndex = dirEntry.FileCount;
            AppendFile(ref dirEntry.FileStart, ref dirEntry.FileCount, in fileEntry);
            dirEntry.Size += fileEntry.Size;
            PropagateDirDeltaLocked(dirIndex, fileEntry.Size, fileDelta: 1, dirDelta: 0);
            return newIndex;
        }
    }

    internal bool TryRemoveFileByNameId(int dirIndex, int nameId, out long removedSize)
    {
        lock (_facadeLock)
        {
            ref var dirEntry = ref GetDirectoryRef(dirIndex);

            if (dirEntry.FileCount <= 0)
            {
                removedSize = 0;
                return false;
            }

            var span = GetSpan(dirEntry.FileStart, dirEntry.FileCount);

            for (var i = 0; i < span.Length; i++)
            {
                if (span[i].NameId == nameId)
                {
                    return TryRemoveFileAtSlotSwapLocked(dirIndex, i, out removedSize, out _);
                }
            }

            removedSize = 0;
            return false;
        }
    }

    internal bool TryRemoveFileAtSlotSwap(int dirIndex, int slotIndex, out long removedSize, out int swappedNameId)
    {
        lock (_facadeLock)
        {
            return TryRemoveFileAtSlotSwapLocked(dirIndex, slotIndex, out removedSize, out swappedNameId);
        }
    }

    internal void DetachDirectoryInArena(int dirIndex)
    {
        lock (_facadeLock)
        {
            ref var entry = ref GetDirectoryRef(dirIndex);

            if (entry.IsDetached || entry.ParentIndex < 0)
            {
                return;
            }

            var parentIndex = entry.ParentIndex;

            if (!UnlinkChildDirectoryLocked(parentIndex, dirIndex))
            {
                return;
            }

            entry.SetDetached(true);
            int removedFiles;
            int removedDirs;

            if (entry.TotalFileCount >= 0 && entry.TotalDirCount >= 0)
            {
                removedFiles = entry.TotalFileCount;
                removedDirs = entry.TotalDirCount;
            }
            else
            {
                ComputeSubtreeCountsLocked(dirIndex, out var computedFiles, out var computedDirs);
                removedFiles = entry.TotalFileCount >= 0 ? entry.TotalFileCount : computedFiles;
                removedDirs = entry.TotalDirCount >= 0 ? entry.TotalDirCount : computedDirs;
            }

            PropagateDirDeltaLocked(parentIndex, -entry.TotalSize, -removedFiles, -(removedDirs + 1));
        }
    }

    internal void AttachDirectoryInArena(int parentIndex, int dirIndex)
    {
        lock (_facadeLock)
        {
            ref var entry = ref GetDirectoryRef(dirIndex);

            if (!entry.IsDetached)
            {
                return;
            }

            LinkChildDirectoryLocked(parentIndex, dirIndex);
            int addedFiles;
            int addedDirs;

            if (entry.TotalFileCount >= 0 && entry.TotalDirCount >= 0)
            {
                addedFiles = entry.TotalFileCount;
                addedDirs = entry.TotalDirCount;
            }
            else
            {
                ComputeSubtreeCountsLocked(dirIndex, out var computedFiles, out var computedDirs);
                addedFiles = entry.TotalFileCount >= 0 ? entry.TotalFileCount : computedFiles;
                addedDirs = entry.TotalDirCount >= 0 ? entry.TotalDirCount : computedDirs;
            }

            PropagateDirDeltaLocked(parentIndex, entry.TotalSize, addedFiles, addedDirs + 1);
        }
    }

    internal void ComputeSubtreeCounts(int dirIndex, out int totalFiles, out int totalDirs)
    {
        lock (_facadeLock)
        {
            ComputeSubtreeCountsLocked(dirIndex, out totalFiles, out totalDirs);
        }
    }

    internal int CountTopLevelMarkedInSubtreeLocked(int dirIndex)
    {
        if (GetDirectoryRef(dirIndex).IsDeleted)
        {
            return 1;
        }

        var count = 0;
        var stack = new Stack<int>();
        stack.Push(dirIndex);

        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            ref readonly var entry = ref GetDirectoryRef(cur);

            for (var child = entry.FirstChildDir; child >= 0;)
            {
                ref readonly var childEntry = ref GetDirectoryRef(child);

                if (childEntry.IsDeleted)
                {
                    count++;
                }
                else
                {
                    stack.Push(child);
                }

                child = childEntry.NextSiblingDir;
            }

            if (entry.FileCount > 0)
            {
                var files = GetSpan(entry.FileStart, entry.FileCount);

                for (var i = 0; i < files.Length; i++)
                {
                    if (files[i].IsDeleted)
                    {
                        count++;
                    }
                }
            }
        }

        return count;
    }

    internal bool TryRecycleDirectorySlotLocked(int dirIndex)
    {
        if (dirIndex <= 0 || dirIndex >= _dirCount)
        {
            return false;
        }

        ref var entry = ref GetDirectoryRef(dirIndex);

        if ((!entry.IsDetached && entry.ParentIndex >= 0) || entry.FirstChildDir >= 0 || entry.FileCount != 0)
        {
            return false;
        }

        if (_dirFacades is not null && _dirFacades.TryGetValue(dirIndex, out var weak))
        {
            if (weak.TryGetTarget(out _))
            {
                return false;
            }

            _dirFacades.Remove(dirIndex);
        }

        _syntheticParents?.Remove(dirIndex);
        SetDirectoryIdentity(dirIndex, 0);
        entry = new()
        {
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            TotalFileCount = -1,
            TotalDirCount = -1,
            Flags = DirectoryEntry.DetachedFlag,
        };
        _freeDirSlots ??= new();
        _freeDirSlots.Push(dirIndex);
        return true;
    }

    private bool TryRemoveFileAtSlotSwapLocked(int dirIndex, int slotIndex, out long removedSize, out int swappedNameId)
    {
        ref var dirEntry = ref GetDirectoryRef(dirIndex);

        if (slotIndex < 0 || slotIndex >= dirEntry.FileCount)
        {
            removedSize = 0;
            swappedNameId = -1;
            return false;
        }

        var span = GetWritableSpan(dirEntry.FileStart, dirEntry.FileCount);
        var lastIndex = dirEntry.FileCount - 1;
        var removedEntry = span[slotIndex];
        var removedName = Names.GetString(removedEntry.NameId);

        if (slotIndex == lastIndex)
        {
            swappedNameId = -1;
        }
        else
        {
            var swappedEntry = span[lastIndex];
            swappedNameId = swappedEntry.NameId;
            span[slotIndex] = swappedEntry;
        }

        span[lastIndex] = default;
        dirEntry.FileCount = lastIndex;

        if (_fileIdentities is not null || _largeFileIdentities is not null)
        {
            if (slotIndex != lastIndex)
            {
                var swappedIdentity = GetFileIdentity(dirEntry.FileStart, lastIndex);
                SetFileIdentity(dirEntry.FileStart, slotIndex, swappedIdentity);
            }

            SetFileIdentity(dirEntry.FileStart, lastIndex, 0);
        }

        if (_dirFacades is not null
            && _dirFacades.TryGetValue(dirIndex, out var weakDir)
            && weakDir.TryGetTarget(out var dirFacade)
            && _facades is not null
            && _facades.TryGetValue(dirFacade, out var map))
        {
            if (map.Remove(slotIndex, out var removedFacade))
            {
                removedFacade.Detach(removedName, in removedEntry);
            }

            if (slotIndex != lastIndex && map.Remove(lastIndex, out var swappedFacade))
            {
                map[slotIndex] = swappedFacade;
                swappedFacade.UpdateSlabIndex(slotIndex);
            }

            if (map.Count == 0)
            {
                _facades.Remove(dirFacade);
            }
        }

        removedSize = removedEntry.Size;
        dirEntry.Size -= removedSize;
        PropagateDirDeltaLocked(dirIndex, -removedSize, fileDelta: -1, dirDelta: 0);
        return true;
    }

    private bool RemoveFileLocked(DirectorySpace dir, int fileStart, ref int fileCount, FileSpace file, out long removedSize)
    {
        if (!file.IsAttachedToLocked(dir))
        {
            removedSize = 0;
            return false;
        }

        var removedIndex = file.SlabIndex;
        var span = GetWritableSpan(fileStart, fileCount);
        var removedEntry = span[removedIndex];
        var removedName = Names.GetString(removedEntry.NameId);

        if (removedIndex < (fileCount - 1))
        {
            span[(removedIndex + 1)..].CopyTo(span[removedIndex..]);
        }

        span[fileCount - 1] = default;

        if (_fileIdentities is not null || _largeFileIdentities is not null)
        {
            for (var i = removedIndex; i < fileCount - 1; i++)
            {
                SetFileIdentity(fileStart, i, GetFileIdentity(fileStart, i + 1));
            }

            SetFileIdentity(fileStart, fileCount - 1, 0);
        }

        fileCount--;
        file.Detach(removedName, in removedEntry);

        if (_facades is not null && _facades.TryGetValue(dir, out var map))
        {
            map.Remove(removedIndex);

            if (map.Count == 0)
            {
                _facades.Remove(dir);
            }
            else
            {
                ShiftFacadesAfterRemoval(map, removedIndex);
            }
        }

        removedSize = removedEntry.Size;
        return true;
    }

    private void EnsureDirectoryCapacityLocked(int requiredCount)
    {
        var requiredChunks = (int)(((long)requiredCount + DirChunkMask) >> DirChunkShift);

        while (_dirChunkCount < requiredChunks)
        {
            if (_dirChunkCount == _dirChunks.Length)
            {
                var next = new DirectoryEntry[_dirChunks.Length * 2][];
                Array.Copy(_dirChunks, next, _dirChunkCount);
                Volatile.Write(ref _dirChunks, next);
            }

            Volatile.Write(ref _dirChunks[_dirChunkCount], new DirectoryEntry[DirChunkSize]);
            Volatile.Write(ref _dirChunkCount, _dirChunkCount + 1);
        }
    }

    private void PruneDeadDirectoryFacadesLocked()
    {
        if (_dirFacades is null)
        {
            return;
        }

        List<int>? dead = null;

        foreach (var pair in _dirFacades)
        {
            if (!pair.Value.TryGetTarget(out _))
            {
                dead ??= [];
                dead.Add(pair.Key);
            }
        }

        if (dead is not null)
        {
            for (var i = 0; i < dead.Count; i++)
            {
                _dirFacades.Remove(dead[i]);
            }
        }

        _dirFacadePruneThreshold = Math.Max(InitialDirFacadePruneThreshold, _dirFacades.Count * 2);
    }

    private void LinkChildDirectoryLocked(int parentIndex, int childIndex)
    {
        ref var parent = ref GetDirectoryRef(parentIndex);
        ref var child = ref GetDirectoryRef(childIndex);
        child.ParentIndex = parentIndex;
        child.SetDetached(false);
        child.NextSiblingDir = parent.FirstChildDir;
        parent.FirstChildDir = childIndex;
        parent.SubDirCount++;
    }

    private bool UnlinkChildDirectoryLocked(int parentIndex, int childIndex)
    {
        ref var parent = ref GetDirectoryRef(parentIndex);
        var prev = -1;

        for (var cur = parent.FirstChildDir; cur >= 0;)
        {
            ref var curEntry = ref GetDirectoryRef(cur);
            var next = curEntry.NextSiblingDir;

            if (cur == childIndex)
            {
                if (prev < 0)
                {
                    parent.FirstChildDir = next;
                }
                else
                {
                    GetDirectoryRef(prev).NextSiblingDir = next;
                }

                curEntry.NextSiblingDir = -1;
                parent.SubDirCount--;
                return true;
            }

            prev = cur;
            cur = next;
        }

        return false;
    }

    private void PropagateDirDeltaLocked(int startDirIndex, long sizeDelta, int fileDelta, int dirDelta)
    {
        var cur = startDirIndex;

        for (var depth = 0; depth < MaxTreeDepth && cur >= 0; depth++)
        {
            ref var entry = ref GetDirectoryRef(cur);
            entry.TotalSize += sizeDelta;

            if (entry.TotalFileCount >= 0)
            {
                entry.TotalFileCount += fileDelta;
            }

            if (entry.TotalDirCount >= 0)
            {
                entry.TotalDirCount += dirDelta;
            }

            if (entry.IsDetached)
            {
                break;
            }

            cur = entry.ParentIndex;
        }
    }

    private bool HasMarkedInSubtreeLocked(int dirIndex)
    {
        var stack = new Stack<int>();
        stack.Push(dirIndex);

        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            ref readonly var entry = ref GetDirectoryRef(cur);

            if (entry.IsDeleted)
            {
                return true;
            }

            if (entry.FileCount > 0)
            {
                var files = GetSpan(entry.FileStart, entry.FileCount);

                for (var i = 0; i < files.Length; i++)
                {
                    if (files[i].IsDeleted)
                    {
                        return true;
                    }
                }
            }

            for (var child = entry.FirstChildDir; child >= 0;)
            {
                stack.Push(child);
                child = GetDirectoryRef(child).NextSiblingDir;
            }
        }

        return false;
    }

    private void ComputeSubtreeCountsLocked(int dirIndex, out int totalFiles, out int totalDirs)
    {
        totalFiles = 0;
        totalDirs = 0;
        var stack = new Stack<int>();
        stack.Push(dirIndex);

        while (stack.Count > 0)
        {
            ref readonly var entry = ref GetDirectoryRef(stack.Pop());
            totalFiles += entry.FileCount;
            totalDirs += entry.SubDirCount;

            for (var child = entry.FirstChildDir; child >= 0;)
            {
                stack.Push(child);
                child = GetDirectoryRef(child).NextSiblingDir;
            }
        }
    }

    private int RegisterLargeArrayLocked(FileEntry[] array)
    {
        var largeIndex = _largeCount;

        if (largeIndex == _largeTable.Length)
        {
            var next = new FileEntry[_largeTable.Length * 2][];
            Array.Copy(_largeTable, next, _largeTable.Length);
            Volatile.Write(ref _largeTable, next);
        }

        Volatile.Write(ref _largeTable[largeIndex], array);
        _largeCount = largeIndex + 1;
        return ~largeIndex;
    }

    private static void ShiftFacadesAfterRemoval(Dictionary<int, FileSpace> map, int removedIndex)
    {
        List<int>? toShift = null;

        foreach (var key in map.Keys)
        {
            if (key <= removedIndex)
            {
                continue;
            }

            toShift ??= [];
            toShift.Add(key);
        }

        if (toShift is null)
        {
            return;
        }

        toShift.Sort();

        for (var i = 0; i < toShift.Count; i++)
        {
            var oldIndex = toShift[i];
            var facade = map[oldIndex];
            map.Remove(oldIndex);
            var newIndex = oldIndex - 1;
            map[newIndex] = facade;
            facade.UpdateSlabIndex(newIndex);
        }
    }

    private void EnsureDirectoryIdentityChunksLocked(int requiredChunks)
    {
        if (_dirIdentities is null)
        {
            var initialCap = Math.Max(16, requiredChunks);
            _dirIdentities = new ulong[initialCap][];
        }
        else if (requiredChunks > _dirIdentities.Length)
        {
            var nextCap = _dirIdentities.Length;

            while (nextCap < requiredChunks)
            {
                nextCap *= 2;
            }

            var next = new ulong[nextCap][];
            Array.Copy(_dirIdentities, next, _dirIdentities.Length);
            Volatile.Write(ref _dirIdentities, next);
        }

        for (var i = 0; i < requiredChunks; i++)
        {
            if (_dirIdentities[i] is null)
            {
                Volatile.Write(ref _dirIdentities[i], new ulong[IdentityChunkSize]);
            }
        }
    }

    private void EnsureRegularFileIdentityChunksLocked(int requiredChunks)
    {
        if (_fileIdentities is null)
        {
            var initialCap = Math.Max(64, requiredChunks);
            _fileIdentities = new ulong[initialCap][];
        }
        else if (requiredChunks > _fileIdentities.Length)
        {
            var nextCap = _fileIdentities.Length;

            while (nextCap < requiredChunks)
            {
                nextCap *= 2;
            }

            var next = new ulong[nextCap][];
            Array.Copy(_fileIdentities, next, _fileIdentities.Length);
            Volatile.Write(ref _fileIdentities, next);
        }

        for (var i = 0; i < requiredChunks; i++)
        {
            if (_fileIdentities[i] is null)
            {
                Volatile.Write(ref _fileIdentities[i], new ulong[IdentityChunkSize]);
            }
        }
    }

    private void SetLargeFileIdentityLocked(int largeIndex, int slotIndex, ulong identity)
    {
        if (_largeFileIdentities is null)
        {
            var initialCap = Math.Max(16, largeIndex + 1);
            _largeFileIdentities = new ulong[initialCap][][];
        }
        else if (largeIndex >= _largeFileIdentities.Length)
        {
            var nextCap = _largeFileIdentities.Length;

            while (nextCap <= largeIndex)
            {
                nextCap *= 2;
            }

            var next = new ulong[nextCap][][];
            Array.Copy(_largeFileIdentities, next, _largeFileIdentities.Length);
            Volatile.Write(ref _largeFileIdentities, next);
        }

        var arrayLen = Volatile.Read(ref _largeTable)[largeIndex].Length;
        var requiredChunks = Math.Max((slotIndex >>> IdentityChunkShift) + 1, (arrayLen + IdentityChunkMask) >>> IdentityChunkShift);
        var chunks = _largeFileIdentities[largeIndex];

        if (chunks is null)
        {
            chunks = new ulong[requiredChunks][];
            Volatile.Write(ref _largeFileIdentities[largeIndex], chunks);
        }
        else if (requiredChunks > chunks.Length)
        {
            var nextChunks = new ulong[requiredChunks][];
            Array.Copy(chunks, nextChunks, chunks.Length);
            chunks = nextChunks;
            Volatile.Write(ref _largeFileIdentities[largeIndex], chunks);
        }

        var c = slotIndex >>> IdentityChunkShift;
        var off = slotIndex & IdentityChunkMask;
        var chunk = chunks[c];
        var maxForChunk = Math.Min(IdentityChunkSize, Math.Max(off + 1, arrayLen - (c << IdentityChunkShift)));

        if (chunk is null)
        {
            chunk = new ulong[maxForChunk];
            Volatile.Write(ref chunks[c], chunk);
        }
        else if (off >= chunk.Length)
        {
            var nextChunk = new ulong[maxForChunk];
            Array.Copy(chunk, nextChunk, chunk.Length);
            chunk = nextChunk;
            Volatile.Write(ref chunks[c], chunk);
        }

        chunk[off] = identity;
    }

    private void ClearLargeFileIdentityIfPresent(int largeIndex, int slotIndex)
    {
        var largeTable = Volatile.Read(ref _largeFileIdentities);

        if (largeTable is null || largeIndex >= largeTable.Length)
        {
            return;
        }

        var chunks = Volatile.Read(ref largeTable[largeIndex]);

        if (chunks is null)
        {
            return;
        }

        var c = slotIndex >>> IdentityChunkShift;

        if (c >= chunks.Length)
        {
            return;
        }

        var chunk = Volatile.Read(ref chunks[c]);
        var off = slotIndex & IdentityChunkMask;

        if (chunk is not null && off < chunk.Length)
        {
            chunk[off] = 0;
        }
    }

    private void ClearLargeFileIdentitiesRangeLocked(int largeIndex, int startSlot, int count)
    {
        if (_largeFileIdentities is null || largeIndex >= _largeFileIdentities.Length || _largeFileIdentities[largeIndex] is null)
        {
            return;
        }

        for (var i = 0; i < count; i++)
        {
            ClearLargeFileIdentityIfPresent(largeIndex, startSlot + i);
        }
    }

    private void MigrateRegularFileIdentitiesToLargeLocked(int oldFileStart, int count, int newLargeIndex)
    {
        if (_fileIdentities is null || count <= 0)
        {
            return;
        }

        for (var i = 0; i < count; i++)
        {
            var id = GetFileIdentity(oldFileStart, i);

            if (id != 0)
            {
                SetLargeFileIdentityLocked(newLargeIndex, i, id);
                SetFileIdentity(oldFileStart, i, 0);
            }
        }
    }
}

internal sealed class FileSlabWriter(ScanTreeStore store)
{
    private const int InitialChunkCapacity = 256;
    private const int MaxSohChunkCapacity = 2048;

    private FileEntry[]? _chunk;
    private int _chunkIndex;
    private int _offset;
    private int _nextChunkCapacity = InitialChunkCapacity;

    public Span<FileEntry> AllocateSlice(int count, out int fileStart)
    {
        if (count <= 0)
        {
            fileStart = 0;
            return Span<FileEntry>.Empty;
        }

        if (count > ScanTreeStore.ChunkSize)
        {
            fileStart = store.AllocateLargeArray(count, out var large);
            return large;
        }

        if (_chunk is null || (_offset + count) > _chunk.Length)
        {
            var capacity = count > MaxSohChunkCapacity
                ? ScanTreeStore.ChunkSize
                : (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(count, _nextChunkCapacity));

            if (!store.TryAllocateChunk(capacity, out var nextChunkIndex, out var nextChunk))
            {
                fileStart = store.AllocateLargeArray(count, out var fallback);
                return fallback;
            }

            _chunk = nextChunk;
            _chunkIndex = nextChunkIndex;
            _offset = 0;
            _nextChunkCapacity = capacity >= MaxSohChunkCapacity
                ? ScanTreeStore.ChunkSize
                : capacity * 2;
        }

        var slice = _chunk!.AsSpan(_offset, count);
        fileStart = (_chunkIndex << ScanTreeStore.ChunkShift) | _offset;
        _offset += count;
        return slice;
    }

    public void WriteFiles(ReadOnlySpan<FileEntry> source, out int fileStart)
    {
        if (source.IsEmpty)
        {
            fileStart = 0;
            return;
        }

        source.CopyTo(AllocateSlice(source.Length, out fileStart));
    }
}
