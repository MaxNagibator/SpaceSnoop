using SpaceSnoop.Core.Domain;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace SpaceSnoop.Core.Mft;

internal static class MftReader
{
    private const int BlockBytes = 4 * 1024 * 1024;
    private const int BufferAlignment = 4096;
    private const int ReadThreadCeiling = 8;
    private const long MinBytesPerWorker = 4 * 1024 * 1024;
    private const int SmallVolumeActiveThreshold = 65_536;
    private const int SmallVolumeNameTableShards = 16;
    private const int LargeVolumeNameTableShards = 64;

    private const int ResidentHeaderBytes = 0x16;
    private const int NonResidentHeaderBytes = 0x38;
    private const int FileNameHeaderBytes = 0x42;
    private const int AttributeListEntryBytes = 0x1A;
    private const long AttributeListLimitBytes = 1 << 20;

    public static MftAvailability Probe(string path)
    {
        var availability = TryOpenVolume(path, out _, out var volume, out _);
        volume?.Dispose();
        return availability;
    }

    public static char? VolumeLetter(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));

        if (root is null || root.Length < 2 || root[1] != ':')
        {
            return null;
        }

        var letter = char.ToUpperInvariant(root[0]);
        return letter is >= 'A' and <= 'Z' ? letter : null;
    }

    // TODO: том читается на ходу, без теневой копии, поэтому запись, изменённая после прохода своего
    // участка, приезжает в устаревшем виде, а выросший за время чтения $MFT остаётся недочитанным.
    // Триггер апгрейда: расхождения начнут попадаться в отчётах – тогда снимать VSS-снимок (`IVssBackupComponents`)
    // и читать его, ценой прав и времени на создание снимка.
    public static MftTable Read(char letter, ScanProgress? progress, CancellationToken cancel)
    {
        using var volume = MftFileVolume.Open(letter);

        return Read(volume, letter, ResolveThreads(letter), BlockBytes, progress, cancel);
    }

    public static int ResolveThreads(char letter)
    {
        return StorageMedia.LimitParallelism($@"{letter}:\", Math.Min(Environment.ProcessorCount, ReadThreadCeiling));
    }

    internal static MftAvailability CheckFixedVolume(string path, out char letter)
    {
        letter = default;

        if (!OperatingSystem.IsWindows())
        {
            return MftAvailability.NotNtfs;
        }

        var candidate = VolumeLetter(path);

        if (candidate is null)
        {
            return MftAvailability.NotFixedVolume;
        }

        letter = candidate.Value;

        try
        {
            var drive = new DriveInfo(letter.ToString());

            if (drive.DriveType is DriveType.Network or DriveType.CDRom or DriveType.NoRootDirectory)
            {
                return MftAvailability.NotFixedVolume;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return MftAvailability.NotFixedVolume;
        }

        return MftAvailability.Available;
    }

    internal static MftAvailability TryOpenVolume(
        string path,
        out char letter,
        out MftFileVolume? volume,
        out byte[]? boot)
    {
        volume = null;
        boot = null;

        var fixedCheck = CheckFixedVolume(path, out letter);

        if (fixedCheck != MftAvailability.Available)
        {
            return fixedCheck;
        }

        return TryOpenCheckedVolume(letter, out volume, out boot);
    }

    internal static MftAvailability TryOpenCheckedVolume(
        char letter,
        out MftFileVolume? volume,
        out byte[]? boot)
    {
        volume = null;
        boot = null;
        MftFileVolume? opened = null;

        try
        {
            opened = MftFileVolume.Open(letter);
            var sector = new byte[MftRawDiskGuard.BootSectorBytes];
            opened.ReadAt(0, sector);

            if (!MftLayout.IsNtfs(sector))
            {
                opened.Dispose();
                return MftAvailability.NotNtfs;
            }

            volume = opened;
            opened = null;
            boot = sector;
            return MftAvailability.Available;
        }
        catch (UnauthorizedAccessException)
        {
            opened?.Dispose();
            return MftAvailability.AccessDenied;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            opened?.Dispose();
            return MftAvailability.Failed;
        }
    }

    internal static MftBootInfo ParseBoot(ReadOnlySpan<byte> boot, char letter)
    {
        if (boot.Length < MftRawDiskGuard.BootSectorBytes || !MftLayout.IsNtfs(boot))
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.NotNtfs", letter));
        }

        var bytesPerSector = BinaryPrimitives.ReadUInt16LittleEndian(boot[0x0B..]);
        var sectorsPerCluster = boot[0x0D];

        if (bytesPerSector == 0 || sectorsPerCluster == 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.InvalidBoot", letter));
        }

        var bytesPerCluster = bytesPerSector * sectorsPerCluster;
        var mftCluster = BinaryPrimitives.ReadInt64LittleEndian(boot[0x30..]);
        var recordSizeRaw = (sbyte)boot[0x40];
        var recordSize = 0;

        if (recordSizeRaw > 0)
        {
            recordSize = recordSizeRaw * bytesPerCluster;
        }
        else if (recordSizeRaw >= -30)
        {
            recordSize = 1 << -recordSizeRaw;
        }

        if (recordSize < bytesPerSector || recordSize > BlockBytes || recordSize % bytesPerSector != 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.InvalidRecordSize", letter, recordSize));
        }

        if (mftCluster <= 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.InvalidMftCluster", letter, mftCluster));
        }

        return new(bytesPerSector, bytesPerCluster, mftCluster, recordSize);
    }

    internal static MftTable Read(
        IMftVolume volume,
        char letter,
        int threads,
        int blockBytes,
        ScanProgress? progress,
        CancellationToken cancel)
    {
        return Read(volume, letter, threads, blockBytes, progress, prefetchedBoot: null, partitionExtentLength: null, cancel);
    }

    internal static MftTable Read(
        IMftVolume volume,
        char letter,
        int threads,
        int blockBytes,
        ScanProgress? progress,
        byte[]? prefetchedBoot,
        long? partitionExtentLength,
        CancellationToken cancel,
        long? minMftBytes = null)
    {
        cancel.ThrowIfCancellationRequested();

        byte[] boot;

        if (prefetchedBoot is null)
        {
            boot = new byte[MftRawDiskGuard.BootSectorBytes];
            volume.ReadAt(0, boot);
        }
        else
        {
            boot = prefetchedBoot;
        }

        var info = ParseBoot(boot, letter);
        var bytesPerSector = info.BytesPerSector;
        var bytesPerCluster = info.BytesPerCluster;
        var mftCluster = info.MftCluster;
        var recordSize = info.RecordSize;

        volume.SetSectorSize(bytesPerSector);

        var self = new byte[recordSize];
        volume.ReadAt(mftCluster * bytesPerCluster, self);

        var deferVolumeReady = partitionExtentLength is not null || minMftBytes is not null;

        if (!deferVolumeReady)
        {
            progress?.NotifyVolumeReady();
        }

        if (!"FILE"u8.SequenceEqual(self.AsSpan(0, 4)) || !MftLayout.ApplyFixup(self, bytesPerSector))
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.SelfRecordUnreadable", letter));
        }

        var (runs, mftBytes) = ReadSelfTableLayout(self, volume, bytesPerCluster, recordSize, bytesPerSector, letter, out var attributeList);

        if (minMftBytes is { } expectedBytes && mftBytes < expectedBytes)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.MftSmallerThanNtfs", letter, mftBytes, expectedBytes));
        }

        if (partitionExtentLength is { } extentLength
            && !MftRawDiskGuard.ValidateRunsWithinPartition(runs, extentLength, bytesPerCluster, out var runReason))
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.VolumeReason", letter, runReason));
        }

        if (deferVolumeReady)
        {
            progress?.NotifyVolumeReady();
        }

        if (mftBytes <= 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.InvalidMftSize", letter, mftBytes));
        }

        var total = mftBytes / recordSize;

        if (total > int.MaxValue)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.TooManyRecords", letter, total));
        }

        var records = (int)total;

        if (records == 0)
        {
            return new([], new(), [], new(1));
        }

        var map = new MftMap(runs, bytesPerCluster);
        var needed = (long)records * recordSize;

        if (map.Length < needed)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.IncompleteMap", letter, map.Length, needed));
        }

        var alignment = Math.Max(bytesPerSector, BufferAlignment);
        var bitmap = TryReadSelfBitmap(
            self,
            attributeList,
            volume,
            map,
            bytesPerCluster,
            recordSize,
            bytesPerSector,
            records,
            alignment,
            partitionExtentLength,
            cancel);
        var activeRecords = bitmap is null ? records : CountActiveRecords(bitmap, records);
        var nameTableShards = activeRecords < SmallVolumeActiveThreshold
            ? SmallVolumeNameTableShards
            : LargeVolumeNameTableShards;
        var initialNameSlotsPerShard = Math.Clamp(
            (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(256, activeRecords / (nameTableShards * 2))),
            256,
            1 << 16);
        var store = ScanTreeStore.CreateWithNameSlots(nameTableShards, singleWriter: false, initialNameSlotsPerShard);
        var blockRecords = Math.Max(1, blockBytes / recordSize);
        var granularityRecords = Math.Max(64, bytesPerCluster / recordSize);
        var spans = BuildReadSpans(bitmap, records, blockRecords, granularityRecords, out var totalReadRecords, out var maxSpanRecords);
        var entries = GC.AllocateUninitializedArray<MftEntry>(records);

        if (totalReadRecords < records)
        {
            ClearSkippedRanges(entries, spans, records);
        }

        var totalReadBytes = (long)totalReadRecords * recordSize;
        var maxSpanBytes = (long)maxSpanRecords * recordSize;
        var alignedMaxSpan = (int)Math.Min((long)blockRecords * recordSize, AlignUp(maxSpanBytes, alignment));
        var workerBufferBytes = Math.Max(alignment, alignedMaxSpan);
        var maxWorkersByBytes = (int)Math.Max(1L, (totalReadBytes + MinBytesPerWorker - 1) / MinBytesPerWorker);
        var workerCount = Math.Min(spans.Count, Math.Min(Math.Max(1, threads), maxWorkersByBytes));
        MftPart[] parts;

        if (spans.Count == 0)
        {
            progress?.Announce(() => CoreLoc.Format("Mft.Stage.ReadingVolume", letter, 100));
            parts = [];
        }
        else if (threads <= 1 || workerCount <= 1)
        {
            var singlePart = ReadSingleWorkerAsync(
                volume,
                map,
                letter,
                spans,
                workerBufferBytes,
                recordSize,
                bytesPerSector,
                alignment,
                entries,
                store.Names,
                progress,
                cancel).GetAwaiter().GetResult();
            parts = [singlePart];
        }
        else
        {
            parts = new MftPart[workerCount];
            var nextSpan = -1;
            var completed = 0;
            var options = new ParallelOptions
            {
                CancellationToken = cancel,
                MaxDegreeOfParallelism = workerCount,
            };

            try
            {
                Parallel.For(
                    0,
                    workerCount,
                    options,
                    workerIndex =>
                    {
                        var part = new MftPart();
                        parts[workerIndex] = part;
                        var buffer = new MftAlignedBuffer(workerBufferBytes, alignment);
                        var nameCache = LocalNameCache.Create();
                        var target = new MftPendingTarget(part, null);

                        while (true)
                        {
                            cancel.ThrowIfCancellationRequested();
                            var spanIndex = Interlocked.Increment(ref nextSpan);

                            if (spanIndex >= spans.Count)
                            {
                                break;
                            }

                            var readSpan = spans[spanIndex];
                            var start = readSpan.StartRecord;
                            var count = readSpan.RecordCount;
                            entries.AsSpan(start, count).Clear();
                            var span = buffer.Span(count * recordSize);

                            map.Read(volume, (long)start * recordSize, span);

                            for (var offset = 0; offset < count; offset++)
                            {
                                ParseCore(
                                    span.Slice(offset * recordSize, recordSize),
                                    bytesPerSector,
                                    start + offset,
                                    entries,
                                    target,
                                    part.Statistics,
                                    store.Names,
                                    nameCache);
                            }

                            var percent = Interlocked.Increment(ref completed) * 100L / spans.Count;
                            progress?.Announce(() => CoreLoc.Format("Mft.Stage.ReadingVolume", letter, percent));
                        }
                    });
            }
            catch (AggregateException exception)
            {
                ExceptionDispatchInfo.Capture(exception.Flatten().InnerExceptions[0]).Throw();
            }
        }

        var pending = new MftPending();
        var statistics = new MftStatistics();
        var namelessCandidates = new List<int>();

        Merge(parts, pending, statistics, namelessCandidates);
        ApplyPending(entries, pending, statistics, namelessCandidates);

        var skippedRecords = records - totalReadRecords;

        if (skippedRecords > 0)
        {
            statistics.RecordsScanned += skippedRecords;
        }

        return new(entries, statistics, pending.Alternates, store);
    }

    private static async Task<MftPart> ReadSingleWorkerAsync(
        IMftVolume volume,
        MftMap map,
        char letter,
        List<MftReadSpan> spans,
        int bufferBytes,
        int recordSize,
        int bytesPerSector,
        int alignment,
        MftEntry[] entries,
        NameTable nameTable,
        ScanProgress? progress,
        CancellationToken cancel)
    {
        var part = new MftPart();
        var nameCache = LocalNameCache.Create();
        var target = new MftPendingTarget(part, null);
        var buffers = new MftAlignedBuffer?[2];
        buffers[0] = new MftAlignedBuffer(bufferBytes, alignment);
        buffers[1] = spans.Count > 1 ? new MftAlignedBuffer(bufferBytes, alignment) : null;

        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Task? pendingRead = null;

        try
        {
            var currentSlot = 0;
            var first = spans[0];
            pendingRead = map.ReadAsync(
                volume,
                (long)first.StartRecord * recordSize,
                buffers[0]!.Memory(first.RecordCount * recordSize),
                readCts.Token).AsTask();

            for (var index = 0; index < spans.Count; index++)
            {
                cancel.ThrowIfCancellationRequested();

                var ready = pendingRead;
                pendingRead = null;
                await ready!.ConfigureAwait(false);

                var current = spans[index];
                var start = current.StartRecord;
                var count = current.RecordCount;
                var nextIndex = index + 1;
                var nextSlot = currentSlot ^ 1;

                if (nextIndex < spans.Count)
                {
                    var next = spans[nextIndex];
                    pendingRead = map.ReadAsync(
                        volume,
                        (long)next.StartRecord * recordSize,
                        buffers[nextSlot]!.Memory(next.RecordCount * recordSize),
                        readCts.Token).AsTask();
                }

                entries.AsSpan(start, count).Clear();
                var span = buffers[currentSlot]!.Span(count * recordSize);

                for (var offset = 0; offset < count; offset++)
                {
                    ParseCore(
                        span.Slice(offset * recordSize, recordSize),
                        bytesPerSector,
                        start + offset,
                        entries,
                        target,
                        part.Statistics,
                        nameTable,
                        nameCache);
                }

                var percent = (index + 1L) * 100L / spans.Count;
                progress?.Announce(() => CoreLoc.Format("Mft.Stage.ReadingVolume", letter, percent));
                currentSlot = nextSlot;
            }

            return part;
        }
        finally
        {
            if (pendingRead is not null)
            {
                readCts.Cancel();
                await pendingRead.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    internal static void ApplyPending(
        MftEntry[] entries,
        MftPending pending,
        MftStatistics statistics,
        List<int>? namelessCandidates = null)
    {
        foreach (var (index, size) in pending.Sizes)
        {
            if (index < 0 || index >= entries.Length || !entries[index].Present || entries[index].SizeKnown)
            {
                continue;
            }

            if (!MftLayout.SameGeneration(entries[index].Sequence, size.BaseSequence))
            {
                statistics.Partial++;
                continue;
            }

            entries[index].Size = size.Size;
            entries[index].SizeKnown = true;
        }

        foreach (var (index, names) in pending.Alternates)
        {
            if (index < 0 || index >= entries.Length || !entries[index].Present || names.Count == 0)
            {
                continue;
            }

            ref var entry = ref entries[index];

            if (DropStaleNames(names, entry.Sequence))
            {
                statistics.Partial++;
            }

            if (names.Count == 0)
            {
                continue;
            }

            if (!entry.HasName)
            {
                var chosen = names[0];
                names.RemoveAt(0);
                entry.Parent = chosen.Parent;
                entry.ParentSequence = chosen.ParentSequence;
                entry.SetName(chosen.NameId);
            }

            entry.Names = (ushort)Math.Min(ushort.MaxValue, names.Count + 1);

            if (entry.Names > 1)
            {
                statistics.HardLinkedFiles++;
            }
        }

        if (namelessCandidates is not null)
        {
            for (var i = 0; i < namelessCandidates.Count; i++)
            {
                CountNamelessRecord(entries, namelessCandidates[i], statistics);
            }

            return;
        }

        for (var index = MftLayout.FirstUserRecord; index < entries.Length; index++)
        {
            CountNamelessRecord(entries, index, statistics);
        }
    }

    private static void CountNamelessRecord(MftEntry[] entries, int index, MftStatistics statistics)
    {
        if (index < MftLayout.FirstUserRecord || index >= entries.Length)
        {
            return;
        }

        ref var entry = ref entries[index];

        if (!entry.Present || entry.HasName)
        {
            return;
        }

        statistics.Nameless++;

        if (!entry.IsDirectory)
        {
            statistics.NamelessBytes += entry.Size;
        }
    }

    internal static void Parse(
        Span<byte> record,
        int bytesPerSector,
        int index,
        MftEntry[] entries,
        MftPending pending,
        MftStatistics statistics,
        NameTable names)
    {
        Parse(record, bytesPerSector, index, entries, pending, statistics, names, LocalNameCache.Create());
    }

    internal static void Parse(
        Span<byte> record,
        int bytesPerSector,
        int index,
        MftEntry[] entries,
        MftPending pending,
        MftStatistics statistics,
        NameTable nameTable,
        LocalNameCache cache)
    {
        ParseCore(record, bytesPerSector, index, entries, new(null, pending), statistics, nameTable, cache);
    }

    private static void ParseCore(
        Span<byte> record,
        int bytesPerSector,
        int index,
        MftEntry[] entries,
        MftPendingTarget target,
        MftStatistics statistics,
        NameTable nameTable,
        LocalNameCache cache)
    {
        statistics.RecordsScanned++;

        if (!"FILE"u8.SequenceEqual(record[..4]))
        {
            if (record.IndexOfAnyExcept((byte)0) >= 0)
            {
                statistics.Damaged++;
            }

            return;
        }

        if (!MftLayout.ApplyFixup(record, bytesPerSector))
        {
            statistics.Damaged++;
            return;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(record[0x16..]);

        if ((flags & MftLayout.RecordInUse) == 0)
        {
            return;
        }

        statistics.RecordsInUse++;

        var reference = BinaryPrimitives.ReadUInt64LittleEndian(record[0x20..]);
        var baseReference = (long)(reference & MftLayout.ReferenceMask);

        if (reference != 0)
        {
            statistics.Extensions++;

            if (baseReference > int.MaxValue)
            {
                statistics.Partial++;
                return;
            }

            ParseExtension(
                record,
                index,
                (int)baseReference,
                (ushort)(reference >> MftLayout.ReferenceMaskBits),
                target,
                statistics,
                nameTable,
                cache);

            return;
        }

        var entry = new MftEntry
        {
            IsDirectory = (flags & MftLayout.RecordIsDirectory) != 0,
            Parent = -1,
            Names = 1,
            Present = true,
            Sequence = BinaryPrimitives.ReadUInt16LittleEndian(record[MftLayout.RecordSequenceOffset..]),
        };

        var bestNamespace = int.MaxValue;
        var altStart = target.GetAlternateCount(index);
        var mainAltSlot = altStart;
        var position = (int)BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);

        while ((position + 8) <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[position..]);

            if (type == MftLayout.AttributeEnd)
            {
                break;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[(position + 4)..]);

            if (length <= 0 || length > (record.Length - position) || length < ResidentHeaderBytes)
            {
                statistics.Partial++;
                break;
            }

            var attribute = record.Slice(position, length);
            var nonResident = attribute[0x08] != 0;

            if (type == MftLayout.AttributeReparsePoint)
            {
                entry.ReparseUnknown = true;
            }

            if (!nonResident)
            {
                ReadResident(attribute, type, index, ref entry, ref bestNamespace, altStart, ref mainAltSlot, target, nameTable, cache);
            }

            if (type == MftLayout.AttributeData && attribute[0x09] == 0 && !entry.SizeKnown)
            {
                ReadDataSize(attribute, nonResident, ref entry, statistics);
            }

            position += length;
        }

        entries[index] = entry;

        if (index >= MftLayout.FirstUserRecord && !entry.HasName)
        {
            target.AddNamelessCandidate(index);
        }
    }

    private static bool DropStaleNames(List<MftName> names, ushort sequence)
    {
        var write = 0;
        var dropped = false;

        for (var i = 0; i < names.Count; i++)
        {
            if (MftLayout.SameGeneration(sequence, names[i].BaseSequence))
            {
                names[write++] = names[i];
            }
            else
            {
                dropped = true;
            }
        }

        if (write < names.Count)
        {
            names.RemoveRange(write, names.Count - write);
        }

        return dropped;
    }

    private static void Merge(MftPart[] parts, MftPending pending, MftStatistics statistics, List<int> namelessCandidates)
    {
        for (var i = 0; i < parts.Length; i++)
        {
            statistics.Add(parts[i].Statistics);
            namelessCandidates.AddRange(parts[i].NamelessCandidates);
        }

        if (parts.Length == 1)
        {
            var single = parts[0];

            for (var i = 0; i < single.Sizes.Count; i++)
            {
                var item = single.Sizes[i];
                pending.Sizes[item.TargetRecord] = item.Size;
            }

            for (var i = 0; i < single.Alternates.Count; i++)
            {
                var item = single.Alternates[i];
                AddMergedAlternate(pending, item.TargetRecord, item.Name);
            }

            return;
        }

        var sizeCursors = new int[parts.Length];

        while (true)
        {
            var bestPart = -1;
            var bestSource = 0;

            for (var i = 0; i < parts.Length; i++)
            {
                var cursor = sizeCursors[i];
                var list = parts[i].Sizes;

                if (cursor < list.Count && (bestPart < 0 || list[cursor].SourceRecord < bestSource))
                {
                    bestSource = list[cursor].SourceRecord;
                    bestPart = i;
                }
            }

            if (bestPart < 0)
            {
                break;
            }

            var item = parts[bestPart].Sizes[sizeCursors[bestPart]++];
            pending.Sizes[item.TargetRecord] = item.Size;
        }

        var altCursors = new int[parts.Length];

        while (true)
        {
            var bestPart = -1;
            var bestSource = 0;

            for (var i = 0; i < parts.Length; i++)
            {
                var cursor = altCursors[i];
                var list = parts[i].Alternates;

                if (cursor < list.Count && (bestPart < 0 || list[cursor].SourceRecord < bestSource))
                {
                    bestSource = list[cursor].SourceRecord;
                    bestPart = i;
                }
            }

            if (bestPart < 0)
            {
                break;
            }

            var item = parts[bestPart].Alternates[altCursors[bestPart]++];
            AddMergedAlternate(pending, item.TargetRecord, item.Name);
        }
    }

    private static void AddMergedAlternate(MftPending pending, int targetRecord, MftName name)
    {
        if (pending.Alternates.TryGetValue(targetRecord, out var existing))
        {
            existing.Add(name);
        }
        else
        {
            pending.Alternates[targetRecord] = [name];
        }
    }

    private static void ReadDataSize(Span<byte> attribute, bool nonResident, ref MftEntry entry, MftStatistics statistics)
    {
        long size;

        if (nonResident)
        {
            if (attribute.Length < NonResidentHeaderBytes)
            {
                statistics.Partial++;
                return;
            }

            if (BinaryPrimitives.ReadInt64LittleEndian(attribute[0x10..]) != 0)
            {
                return;
            }

            size = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x30..]);
        }
        else
        {
            size = BinaryPrimitives.ReadUInt32LittleEndian(attribute[0x10..]);

            if ((BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x14..]) + size) > attribute.Length)
            {
                statistics.Partial++;
                return;
            }
        }

        if (size < 0)
        {
            statistics.Partial++;
            return;
        }

        entry.Size = size;
        entry.SizeKnown = true;
    }

    private static void ReadResident(
        Span<byte> attribute,
        uint type,
        int index,
        ref MftEntry entry,
        ref int bestNamespace,
        int altStart,
        ref int mainAltSlot,
        MftPendingTarget target,
        NameTable nameTable,
        LocalNameCache cache)
    {
        var valueOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x14..]);

        if (valueOffset >= attribute.Length)
        {
            return;
        }

        var value = attribute[valueOffset..];

        switch (type)
        {
            case MftLayout.AttributeStandardInformation when value.Length >= 0x20:
                entry.CreationFileTime = BinaryPrimitives.ReadInt64LittleEndian(value);
                entry.LastAccessFileTime = BinaryPrimitives.ReadInt64LittleEndian(value[0x18..]);
                break;

            case MftLayout.AttributeFileName when value.Length >= FileNameHeaderBytes:
                var candidateNamespace = value[0x41];
                var candidateLength = value[0x40];

                if (candidateNamespace == MftLayout.NamespaceDos
                    || candidateLength == 0
                    || value.Length < (FileNameHeaderBytes + (candidateLength * 2)))
                {
                    break;
                }

                var parent = BinaryPrimitives.ReadUInt64LittleEndian(value);
                var record = (long)(parent & MftLayout.ReferenceMask);
                var nextParent = record <= int.MaxValue ? (int)record : -1;
                var parentSequence = (ushort)(parent >> MftLayout.ReferenceMaskBits);
                var chars = MemoryMarshal.Cast<byte, char>(value.Slice(FileNameHeaderBytes, candidateLength * 2));
                var nameId = cache.Intern(nameTable, chars);

                if (candidateNamespace < bestNamespace)
                {
                    if (entry.HasName
                        && entry.Parent >= 0
                        && (entry.Parent != nextParent || entry.NameId != nameId))
                    {
                        target.InsertAlternate(index, index, mainAltSlot, new(entry.Parent, entry.ParentSequence, entry.NameId, entry.Sequence));
                    }

                    target.RemoveAlternateMatches(index, altStart, nextParent, nameId);
                    bestNamespace = candidateNamespace;
                    entry.Parent = nextParent;
                    entry.ParentSequence = parentSequence;
                    entry.SetName(nameId);
                    mainAltSlot = target.GetAlternateCount(index);
                }
                else if (record <= int.MaxValue && (entry.Parent != (int)record || entry.NameId != nameId))
                {
                    target.AddAlternate(index, index, new((int)record, parentSequence, nameId, entry.Sequence));
                }

                break;

            case MftLayout.AttributeReparsePoint when value.Length >= 4:
                var reparseTag = BinaryPrimitives.ReadUInt32LittleEndian(value);
                entry.IsReparseLink = (reparseTag & MftLayout.ReparseNameSurrogate) != 0;
                entry.ReparseUnknown = false;
                break;
        }
    }

    private static void ParseExtension(
        Span<byte> record,
        int sourceRecord,
        int baseIndex,
        ushort baseSequence,
        MftPendingTarget target,
        MftStatistics statistics,
        NameTable nameTable,
        LocalNameCache cache)
    {
        var position = (int)BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);

        while ((position + 8) <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[position..]);

            if (type == MftLayout.AttributeEnd)
            {
                return;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[(position + 4)..]);

            if (length <= 0 || length > (record.Length - position) || length < ResidentHeaderBytes)
            {
                statistics.Partial++;
                return;
            }

            var attribute = record.Slice(position, length);

            if (type == MftLayout.AttributeFileName && attribute[0x08] == 0)
            {
                AddName(attribute, baseIndex, sourceRecord, target, baseSequence, nameTable, cache);
            }
            else if (type == MftLayout.AttributeData && attribute[0x09] == 0)
            {
                var entry = new MftEntry();
                ReadDataSize(attribute, attribute[0x08] != 0, ref entry, statistics);

                if (entry.SizeKnown)
                {
                    target.AddSize(baseIndex, sourceRecord, new(entry.Size, baseSequence));
                }
            }

            position += length;
        }
    }

    private static void AddName(
        Span<byte> attribute,
        int index,
        int sourceRecord,
        MftPendingTarget target,
        ushort baseSequence,
        NameTable nameTable,
        LocalNameCache cache)
    {
        var valueOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x14..]);

        if (valueOffset >= attribute.Length)
        {
            return;
        }

        var value = attribute[valueOffset..];

        if (value.Length < FileNameHeaderBytes || value[0x41] == MftLayout.NamespaceDos)
        {
            return;
        }

        var nameLength = value[0x40];

        if (nameLength == 0 || value.Length < (FileNameHeaderBytes + (nameLength * 2)))
        {
            return;
        }

        var reference = BinaryPrimitives.ReadUInt64LittleEndian(value);
        var record = (long)(reference & MftLayout.ReferenceMask);

        if (record > int.MaxValue)
        {
            return;
        }

        var chars = MemoryMarshal.Cast<byte, char>(value.Slice(FileNameHeaderBytes, nameLength * 2));
        var nameId = cache.Intern(nameTable, chars);

        target.AddAlternate(index, sourceRecord, new((int)record, (ushort)(reference >> MftLayout.ReferenceMaskBits), nameId, baseSequence));
    }

    private static MftSelfRuns ReadSelfRuns(
        byte[] record,
        IMftVolume volume,
        int bytesPerCluster,
        int recordSize,
        int bytesPerSector,
        char letter)
    {
        return ReadSelfTableLayout(record, volume, bytesPerCluster, recordSize, bytesPerSector, letter, out _);
    }

    private static MftSelfRuns ReadSelfTableLayout(
        byte[] record,
        IMftVolume volume,
        int bytesPerCluster,
        int recordSize,
        int bytesPerSector,
        char letter,
        out byte[]? attributeList)
    {
        var position = (int)BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(0x14));
        List<MftRun>? runs = null;
        attributeList = null;
        var bytes = 0L;

        while ((position + 8) <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(position));

            if (type == MftLayout.AttributeEnd)
            {
                break;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(position + 4));

            if (length <= 0 || length > (record.Length - position))
            {
                break;
            }

            var attribute = record.AsSpan(position, length);

            if (type == MftLayout.AttributeList)
            {
                attributeList = ReadAttributeList(attribute, volume, bytesPerCluster, letter);
            }
            else if (type == MftLayout.AttributeData && attribute[0x08] != 0 && runs is null)
            {
                var first = ReadFirstExtent(attribute, letter);
                runs = first.Runs;
                bytes = first.Bytes;
            }

            position += length;
        }

        if (runs is null)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.NoNonResidentData", letter));
        }

        if (attributeList is not null)
        {
            AppendExtents(runs, attributeList, volume, bytesPerCluster, recordSize, bytesPerSector, letter);
        }

        return new(runs, bytes);
    }

    private static byte[]? TryReadSelfBitmap(
        byte[] self,
        byte[]? list,
        IMftVolume volume,
        MftMap mftMap,
        int bytesPerCluster,
        int recordSize,
        int bytesPerSector,
        int records,
        int alignment,
        long? partitionExtentLength,
        CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();

        try
        {
            var selfSequence = BinaryPrimitives.ReadUInt16LittleEndian(self.AsSpan(MftLayout.RecordSequenceOffset));
            var maxBitmapBytes = Math.Max(65536L, ((records + 7L) / 8L) + ((long)bytesPerCluster * 16L));
            var baseAttr = FindUnnamedAttribute(self, MftLayout.AttributeBitmap);

            if (baseAttr.Length > 0)
            {
                if (baseAttr[0x08] == 0)
                {
                    return ReadResidentBitmap(baseAttr, records);
                }

                if (!TryReadFirstNonResidentBitmap(baseAttr, maxBitmapBytes, out var runs, out var realSize))
                {
                    return null;
                }

                if (list is not null)
                {
                    var extraExtents = CollectExtents(list, MftLayout.AttributeBitmap, minVcn: 1);

                    if (!TryAppendBitmapExtents(runs!, extraExtents, volume, mftMap, selfSequence, recordSize, bytesPerSector))
                    {
                        return null;
                    }
                }

                return ReadNonResidentBitmap(volume, runs!, realSize, records, bytesPerCluster, bytesPerSector, alignment, partitionExtentLength);
            }

            if (list is null)
            {
                return null;
            }

            var extents = CollectExtents(list, MftLayout.AttributeBitmap, minVcn: 0);

            if (extents.Count == 0 || extents[0].Vcn != 0)
            {
                return null;
            }

            var extRecord = new byte[recordSize];

            if (!TryReadMftExtensionRecord(volume, mftMap, extents[0].Record, extents[0].Sequence, selfSequence, recordSize, bytesPerSector, extRecord))
            {
                return null;
            }

            var extAttr = FindUnnamedAttribute(extRecord, MftLayout.AttributeBitmap);

            if (extAttr.Length == 0)
            {
                return null;
            }

            if (extAttr[0x08] == 0)
            {
                return ReadResidentBitmap(extAttr, records);
            }

            if (!TryReadFirstNonResidentBitmap(extAttr, maxBitmapBytes, out var listRuns, out var listRealSize))
            {
                return null;
            }

            if (extents.Count > 1
                && !TryAppendBitmapExtents(listRuns!, extents, volume, mftMap, selfSequence, recordSize, bytesPerSector, startIndex: 1))
            {
                return null;
            }

            return ReadNonResidentBitmap(volume, listRuns!, listRealSize, records, bytesPerCluster, bytesPerSector, alignment, partitionExtentLength);
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException or OverflowException or ArgumentException)
        {
            return null;
        }
    }

    private static ReadOnlySpan<byte> FindUnnamedAttribute(ReadOnlySpan<byte> record, uint targetType)
    {
        var position = (int)BinaryPrimitives.ReadUInt16LittleEndian(record[0x14..]);

        while ((position + 8) <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record[position..]);

            if (type == MftLayout.AttributeEnd)
            {
                break;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record[(position + 4)..]);

            if (length <= 0 || length > (record.Length - position) || length < ResidentHeaderBytes)
            {
                break;
            }

            var attribute = record.Slice(position, length);

            if (type == targetType && attribute[0x09] == 0)
            {
                return attribute;
            }

            position += length;
        }

        return ReadOnlySpan<byte>.Empty;
    }

    private static byte[]? ReadResidentBitmap(ReadOnlySpan<byte> attribute, int records)
    {
        var valueOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x14..]);
        var valueLength = BinaryPrimitives.ReadUInt32LittleEndian(attribute[0x10..]);

        if (valueOffset < ResidentHeaderBytes
            || valueOffset > attribute.Length
            || valueLength == 0
            || valueLength > (uint)(attribute.Length - valueOffset))
        {
            return null;
        }

        var copyLength = (int)Math.Min(valueLength, (uint)((records + 7L) / 8L));
        return copyLength > 0 ? attribute.Slice(valueOffset, copyLength).ToArray() : null;
    }

    private static bool TryReadFirstNonResidentBitmap(
        ReadOnlySpan<byte> attribute,
        long maxBitmapBytes,
        out List<MftRun>? runs,
        out long realSize)
    {
        runs = null;
        realSize = 0;

        if (attribute.Length < NonResidentHeaderBytes)
        {
            return false;
        }

        if (BinaryPrimitives.ReadInt64LittleEndian(attribute[0x10..]) != 0)
        {
            return false;
        }

        realSize = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x30..]);

        if (realSize <= 0 || realSize > maxBitmapBytes)
        {
            return false;
        }

        var runOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x20..]);

        if (runOffset >= attribute.Length)
        {
            return false;
        }

        runs = MftLayout.DecodeRuns(attribute[runOffset..], out var truncated);
        return !truncated && runs.Count > 0;
    }

    private static bool TryAppendBitmapExtents(
        List<MftRun> runs,
        List<MftExtent> extents,
        IMftVolume volume,
        MftMap mftMap,
        ushort selfSequence,
        int recordSize,
        int bytesPerSector,
        int startIndex = 0)
    {
        var record = new byte[recordSize];

        for (var i = startIndex; i < extents.Count; i++)
        {
            var extent = extents[i];
            var covered = Clusters(runs);

            if (extent.Vcn < covered)
            {
                continue;
            }

            if (extent.Vcn > covered)
            {
                return false;
            }

            if (!TryReadMftExtensionRecord(volume, mftMap, extent.Record, extent.Sequence, selfSequence, recordSize, bytesPerSector, record))
            {
                return false;
            }

            if (!TryReadExtentRuns(record, MftLayout.AttributeBitmap, extent.Vcn, out var extentRuns))
            {
                return false;
            }

            runs.AddRange(extentRuns!);
        }

        return true;
    }

    private static bool TryReadMftExtensionRecord(
        IMftVolume volume,
        MftMap mftMap,
        int recordNumber,
        ushort expectedSequence,
        ushort selfSequence,
        int recordSize,
        int bytesPerSector,
        byte[] buffer)
    {
        var offset = (long)recordNumber * recordSize;

        if (offset < 0 || offset > mftMap.Length || recordSize > mftMap.Length - offset)
        {
            return false;
        }

        mftMap.Read(volume, offset, buffer);

        if (!"FILE"u8.SequenceEqual(buffer.AsSpan(0, 4)) || !MftLayout.ApplyFixup(buffer, bytesPerSector))
        {
            return false;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(0x16));

        if ((flags & MftLayout.RecordInUse) == 0)
        {
            return false;
        }

        var recordSequence = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(MftLayout.RecordSequenceOffset));

        if (expectedSequence != 0 && recordSequence != expectedSequence)
        {
            return false;
        }

        var baseRef = BinaryPrimitives.ReadUInt64LittleEndian(buffer.AsSpan(0x20));
        var baseRecord = (long)(baseRef & MftLayout.ReferenceMask);
        var baseSequence = (ushort)(baseRef >> MftLayout.ReferenceMaskBits);

        return baseRecord == 0 && (selfSequence == 0 || baseSequence == selfSequence);
    }

    private static byte[]? ReadNonResidentBitmap(
        IMftVolume volume,
        List<MftRun> runs,
        long realSize,
        int records,
        int bytesPerCluster,
        int bytesPerSector,
        int alignment,
        long? partitionExtentLength)
    {
        if (partitionExtentLength is { } extentLength
            && !MftRawDiskGuard.ValidateRunsWithinPartition(runs, extentLength, bytesPerCluster, out _))
        {
            return null;
        }

        var bitmapMap = new MftMap(runs, bytesPerCluster);

        if (bitmapMap.Length < realSize)
        {
            return null;
        }

        var neededBytes = (int)Math.Min(realSize, (records + 7L) / 8L);

        if (neededBytes <= 0)
        {
            return null;
        }

        var alignedToSector = AlignUp(neededBytes, bytesPerSector);
        var alignedToBuffer = AlignUp(neededBytes, alignment);
        var readBytes = alignedToBuffer <= bitmapMap.Length ? (int)alignedToBuffer : (int)alignedToSector;

        if (readBytes <= 0 || readBytes > bitmapMap.Length)
        {
            return null;
        }

        var buffer = new MftAlignedBuffer(Math.Max(alignment, readBytes), alignment);
        var span = buffer.Span(readBytes);
        bitmapMap.Read(volume, 0, span);
        return span[..neededBytes].ToArray();
    }

    private static int CountActiveRecords(ReadOnlySpan<byte> bitmap, int records)
    {
        var limit = (int)Math.Min((long)records, (long)bitmap.Length * 8L);
        var active = 0;
        var bit = 0;

        while (bit + 64 <= limit)
        {
            active += BitOperations.PopCount(BinaryPrimitives.ReadUInt64LittleEndian(bitmap[(bit >> 3)..]));
            bit += 64;
        }

        while (bit < limit)
        {
            var byteIndex = bit >> 3;
            var bitOffset = bit & 7;
            var bitsInByte = Math.Min(8 - bitOffset, limit - bit);
            var mask = ((1 << bitsInByte) - 1) << bitOffset;
            active += BitOperations.PopCount((uint)(bitmap[byteIndex] & mask));
            bit += bitsInByte;
        }

        if (limit < records)
        {
            active += records - limit;
        }

        return Math.Clamp(active, 0, records);
    }

    private static List<MftReadSpan> BuildReadSpans(
        byte[]? bitmap,
        int records,
        int blockRecords,
        int granularityRecords,
        out int totalReadRecords,
        out int maxSpanRecords)
    {
        var spans = new List<MftReadSpan>();
        totalReadRecords = 0;
        maxSpanRecords = 0;

        if (bitmap is null)
        {
            for (var start = 0; start < records; start += blockRecords)
            {
                var count = Math.Min(blockRecords, records - start);
                spans.Add(new(start, count));
                totalReadRecords += count;
                if (count > maxSpanRecords)
                {
                    maxSpanRecords = count;
                }
            }

            return spans;
        }

        var rangeStart = -1;
        var rangeEnd = -1;
        var pendingZeroChunks = 0;

        for (var chunkStart = 0; chunkStart < records; chunkStart += granularityRecords)
        {
            var chunkEnd = Math.Min(records, chunkStart + granularityRecords);

            if (IsChunkActive(bitmap, chunkStart, chunkEnd))
            {
                if (rangeStart < 0)
                {
                    rangeStart = chunkStart;
                }

                rangeEnd = chunkEnd;
                pendingZeroChunks = 0;
            }
            else if (rangeStart >= 0)
            {
                pendingZeroChunks++;

                if (pendingZeroChunks > 1)
                {
                    EmitSpans(spans, rangeStart, rangeEnd, blockRecords, ref totalReadRecords, ref maxSpanRecords);
                    rangeStart = -1;
                    rangeEnd = -1;
                    pendingZeroChunks = 0;
                }
            }
        }

        if (rangeStart >= 0)
        {
            EmitSpans(spans, rangeStart, rangeEnd, blockRecords, ref totalReadRecords, ref maxSpanRecords);
        }

        return spans;
    }

    private static bool IsChunkActive(ReadOnlySpan<byte> bitmap, int chunkStart, int chunkEnd)
    {
        var bitmapRecords = (long)bitmap.Length * 8L;

        if (chunkEnd > bitmapRecords)
        {
            return true;
        }

        var bit = chunkStart;

        while (bit + 64 <= chunkEnd)
        {
            if (BinaryPrimitives.ReadUInt64LittleEndian(bitmap[(bit >> 3)..]) != 0)
            {
                return true;
            }

            bit += 64;
        }

        while (bit < chunkEnd)
        {
            var byteIndex = bit >> 3;
            var bitOffset = bit & 7;
            var bitsInByte = Math.Min(8 - bitOffset, chunkEnd - bit);
            var mask = ((1 << bitsInByte) - 1) << bitOffset;

            if ((bitmap[byteIndex] & mask) != 0)
            {
                return true;
            }

            bit += bitsInByte;
        }

        return false;
    }

    private static void EmitSpans(
        List<MftReadSpan> spans,
        int rangeStart,
        int rangeEnd,
        int blockRecords,
        ref int totalReadRecords,
        ref int maxSpanRecords)
    {
        for (var start = rangeStart; start < rangeEnd; start += blockRecords)
        {
            var count = Math.Min(blockRecords, rangeEnd - start);
            spans.Add(new(start, count));
            totalReadRecords += count;

            if (count > maxSpanRecords)
            {
                maxSpanRecords = count;
            }
        }
    }

    private static void ClearSkippedRanges(MftEntry[] entries, List<MftReadSpan> spans, int records)
    {
        var cursor = 0;

        for (var i = 0; i < spans.Count; i++)
        {
            var span = spans[i];

            if (span.StartRecord > cursor)
            {
                entries.AsSpan(cursor, span.StartRecord - cursor).Clear();
            }

            cursor = span.StartRecord + span.RecordCount;
        }

        if (cursor < records)
        {
            entries.AsSpan(cursor, records - cursor).Clear();
        }
    }

    private static long AlignUp(long value, int alignment)
    {
        return (value + alignment - 1) / alignment * alignment;
    }

    private static MftSelfRuns ReadFirstExtent(Span<byte> attribute, char letter)
    {
        if (attribute.Length < NonResidentHeaderBytes)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.DataHeaderTruncated", letter));
        }

        if (BinaryPrimitives.ReadInt64LittleEndian(attribute[0x10..]) != 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.DataWrongStart", letter));
        }

        var runOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x20..]);

        if (runOffset >= attribute.Length)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.DataRunlistOutside", letter));
        }

        var realSize = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x30..]);
        var runs = MftLayout.DecodeRuns(attribute[runOffset..], out var truncated);

        if (truncated || runs.Count == 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.DataRunlistIncomplete", letter));
        }

        return new(runs, realSize);
    }

    private static byte[] ReadAttributeList(Span<byte> attribute, IMftVolume volume, int bytesPerCluster, char letter)
    {
        if (attribute[0x08] == 0)
        {
            var valueOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x14..]);
            var valueLength = (int)BinaryPrimitives.ReadUInt32LittleEndian(attribute[0x10..]);

            if ((valueOffset + valueLength) > attribute.Length)
            {
                throw new InvalidDataException(CoreLoc.Format("Mft.Error.AttrListTruncated", letter));
            }

            return attribute.Slice(valueOffset, valueLength).ToArray();
        }

        if (attribute.Length < NonResidentHeaderBytes)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.AttrListHeaderTruncated", letter));
        }

        var size = BinaryPrimitives.ReadInt64LittleEndian(attribute[0x30..]);

        if (size <= 0 || size > AttributeListLimitBytes)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.AttrListInvalidSize", letter, size));
        }

        var runOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x20..]);

        if (runOffset >= attribute.Length)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.AttrListRunlistOutside", letter));
        }

        var runs = MftLayout.DecodeRuns(attribute[runOffset..], out var truncated);

        if (truncated || runs.Count == 0)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.AttrListRunlistIncomplete", letter));
        }

        var map = new MftMap(runs, bytesPerCluster);
        var aligned = (size + bytesPerCluster - 1) / bytesPerCluster * bytesPerCluster;

        if (map.Length < aligned)
        {
            throw new InvalidDataException(CoreLoc.Format("Mft.Error.AttrListIncompleteMap", letter, map.Length, size));
        }

        var value = new byte[aligned];
        map.Read(volume, 0, value);

        return value[..(int)size];
    }

    private static void AppendExtents(
        List<MftRun> runs,
        byte[] list,
        IMftVolume volume,
        int bytesPerCluster,
        int recordSize,
        int bytesPerSector,
        char letter)
    {
        var record = new byte[recordSize];

        foreach (var extent in CollectExtents(list, MftLayout.AttributeData, minVcn: 1))
        {
            var covered = Clusters(runs);

            if (extent.Vcn < covered)
            {
                continue;
            }

            if (extent.Vcn > covered)
            {
                throw new InvalidDataException(CoreLoc.Format("Mft.Error.ExtentGap", letter, covered, extent.Vcn));
            }

            var map = new MftMap(runs, bytesPerCluster);
            var offset = (long)extent.Record * recordSize;

            if ((offset + recordSize) > map.Length)
            {
                throw new InvalidDataException(CoreLoc.Format("Mft.Error.ExtensionRecordOutside", letter, extent.Record));
            }

            map.Read(volume, offset, record);

            if (!"FILE"u8.SequenceEqual(record.AsSpan(0, 4)) || !MftLayout.ApplyFixup(record, bytesPerSector))
            {
                throw new InvalidDataException(CoreLoc.Format("Mft.Error.ExtensionRecordUnreadable", letter, extent.Record));
            }

            runs.AddRange(ReadExtentRuns(record, extent, letter));
        }
    }

    private static List<MftExtent> CollectExtents(byte[] list, uint targetType, long minVcn)
    {
        var extents = new List<MftExtent>();
        var position = 0;

        while ((position + AttributeListEntryBytes) <= list.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(list.AsSpan(position));
            var length = BinaryPrimitives.ReadUInt16LittleEndian(list.AsSpan(position + 4));

            if (length < AttributeListEntryBytes || (position + length) > list.Length)
            {
                break;
            }

            var vcn = BinaryPrimitives.ReadInt64LittleEndian(list.AsSpan(position + 0x08));
            var reference = BinaryPrimitives.ReadUInt64LittleEndian(list.AsSpan(position + 0x10));
            var record = (long)(reference & MftLayout.ReferenceMask);
            var sequence = (ushort)(reference >> MftLayout.ReferenceMaskBits);

            if (type == targetType && list[position + 0x06] == 0 && vcn >= minVcn && record is > 0 and <= int.MaxValue)
            {
                extents.Add(new(vcn, (int)record, sequence));
            }

            position += length;
        }

        extents.Sort((left, right) => left.Vcn.CompareTo(right.Vcn));

        return extents;
    }

    private static List<MftRun> ReadExtentRuns(byte[] record, MftExtent extent, char letter)
    {
        if (TryReadExtentRuns(record, MftLayout.AttributeData, extent.Vcn, out var runs))
        {
            return runs!;
        }

        throw new InvalidDataException(CoreLoc.Format("Mft.Error.ExtensionMissingData", letter, extent.Record, extent.Vcn));
    }

    private static bool TryReadExtentRuns(byte[] record, uint targetType, long expectedVcn, out List<MftRun>? runs)
    {
        runs = null;
        var position = (int)BinaryPrimitives.ReadUInt16LittleEndian(record.AsSpan(0x14));

        while ((position + 8) <= record.Length)
        {
            var type = BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(position));

            if (type == MftLayout.AttributeEnd)
            {
                break;
            }

            var length = (int)BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(position + 4));

            if (length <= 0 || length > (record.Length - position))
            {
                break;
            }

            var attribute = record.AsSpan(position, length);

            if (type == targetType
                && attribute[0x08] != 0
                && attribute[0x09] == 0
                && length >= NonResidentHeaderBytes
                && BinaryPrimitives.ReadInt64LittleEndian(attribute[0x10..]) == expectedVcn)
            {
                var runOffset = BinaryPrimitives.ReadUInt16LittleEndian(attribute[0x20..]);

                if (runOffset >= length)
                {
                    break;
                }

                var decoded = MftLayout.DecodeRuns(attribute[runOffset..], out var truncated);

                if (decoded.Count > 0 && !truncated)
                {
                    runs = decoded;
                    return true;
                }

                break;
            }

            position += length;
        }

        return false;
    }

    private static long Clusters(List<MftRun> runs)
    {
        var total = 0L;

        foreach (var run in runs)
        {
            total += run.Count;
        }

        return total;
    }
}

internal readonly record struct MftReadSpan(int StartRecord, int RecordCount);

internal readonly record struct MftExtent(long Vcn, int Record, ushort Sequence = 0);

internal readonly record struct MftSelfRuns(List<MftRun> Runs, long Bytes);

internal sealed class MftPending
{
    public Dictionary<int, MftPendingSize> Sizes { get; } = [];

    public Dictionary<int, List<MftName>> Alternates { get; } = [];
}

internal readonly record struct MftPendingSizeEntry(int TargetRecord, int SourceRecord, MftPendingSize Size);

internal readonly record struct MftPendingAlternateEntry(int TargetRecord, int SourceRecord, MftName Name);

internal readonly struct MftPendingTarget(MftPart? part, MftPending? pending)
{
    public void AddSize(int targetRecord, int sourceRecord, MftPendingSize size)
    {
        if (part is not null)
        {
            part.Sizes.Add(new(targetRecord, sourceRecord, size));
            return;
        }

        pending!.Sizes[targetRecord] = size;
    }

    public int GetAlternateCount(int targetRecord)
    {
        if (part is not null)
        {
            return part.Alternates.Count;
        }

        return pending!.Alternates.TryGetValue(targetRecord, out var existing) ? existing.Count : 0;
    }

    public void AddAlternate(int targetRecord, int sourceRecord, MftName name)
    {
        if (part is not null)
        {
            part.Alternates.Add(new(targetRecord, sourceRecord, name));
            return;
        }

        var alternates = pending!.Alternates.TryGetValue(targetRecord, out var existing)
            ? existing
            : pending.Alternates[targetRecord] = [];
        alternates.Add(name);
    }

    public void InsertAlternate(int targetRecord, int sourceRecord, int position, MftName name)
    {
        if (part is not null)
        {
            part.Alternates.Insert(position, new(targetRecord, sourceRecord, name));
            return;
        }

        var alternates = pending!.Alternates.TryGetValue(targetRecord, out var existing)
            ? existing
            : pending.Alternates[targetRecord] = [];
        alternates.Insert(position, name);
    }

    public void AddNamelessCandidate(int record)
    {
        part?.NamelessCandidates.Add(record);
    }

    public void RemoveAlternateMatches(int targetRecord, int startPosition, int parent, int nameId)
    {
        if (part is not null)
        {
            var list = part.Alternates;

            for (var i = list.Count - 1; i >= startPosition; i--)
            {
                var candidate = list[i].Name;

                if (candidate.Parent == parent && candidate.NameId == nameId)
                {
                    list.RemoveAt(i);
                }
            }

            return;
        }

        if (!pending!.Alternates.TryGetValue(targetRecord, out var alternates))
        {
            return;
        }

        for (var i = alternates.Count - 1; i >= startPosition; i--)
        {
            var candidate = alternates[i];

            if (candidate.Parent == parent && candidate.NameId == nameId)
            {
                alternates.RemoveAt(i);
            }
        }
    }
}

internal sealed class MftPart
{
    public List<MftPendingSizeEntry> Sizes { get; } = [];

    public List<MftPendingAlternateEntry> Alternates { get; } = [];

    public List<int> NamelessCandidates { get; } = [];

    public MftStatistics Statistics { get; } = new();
}

internal sealed class MftAlignedBuffer
{
    private readonly byte[] _data;
    private readonly int _offset;

    public MftAlignedBuffer(int bytes, int alignment)
    {
        _data = GC.AllocateUninitializedArray<byte>(bytes + alignment, pinned: true);
        _offset = (int)((alignment - (Marshal.UnsafeAddrOfPinnedArrayElement(_data, 0).ToInt64() % alignment)) % alignment);
    }

    public Span<byte> Span(int bytes)
    {
        return _data.AsSpan(_offset, bytes);
    }

    public Memory<byte> Memory(int bytes)
    {
        return _data.AsMemory(_offset, bytes);
    }
}

internal sealed class MftMap
{
    private readonly int _bytesPerCluster;
    private readonly MftRun[] _runs;
    private readonly long[] _starts;

    public long Length { get; }

    public MftMap(List<MftRun> runs, int bytesPerCluster)
    {
        _bytesPerCluster = bytesPerCluster;
        _runs = [.. runs];
        _starts = new long[_runs.Length];

        var total = 0L;

        for (var index = 0; index < _runs.Length; index++)
        {
            _starts[index] = total;
            total += _runs[index].Count * bytesPerCluster;
        }

        Length = total;
    }

    public void Read(IMftVolume volume, long logical, Span<byte> buffer)
    {
        ValidateBounds(logical, buffer.Length);

        var written = 0;

        while (written < buffer.Length)
        {
            var (physicalOffset, take) = NextChunk(logical, written, buffer.Length);
            volume.ReadAt(physicalOffset, buffer.Slice(written, take));
            written += take;
        }
    }

    public async ValueTask ReadAsync(IMftVolume volume, long logical, Memory<byte> buffer, CancellationToken cancel)
    {
        ValidateBounds(logical, buffer.Length);

        var written = 0;

        while (written < buffer.Length)
        {
            var (physicalOffset, take) = NextChunk(logical, written, buffer.Length);
            await volume.ReadAtAsync(physicalOffset, buffer.Slice(written, take), cancel).ConfigureAwait(false);
            written += take;
        }
    }

    private void ValidateBounds(long logical, int length)
    {
        if (logical < 0 || (logical + length) > Length)
        {
            throw new EndOfStreamException(CoreLoc.Format("Mft.Error.ReadOutOfLayout", logical, length, Length));
        }
    }

    private (long PhysicalOffset, int Take) NextChunk(long logical, int written, int totalLength)
    {
        var position = logical + written;
        var index = Find(position);
        var inside = position - _starts[index];
        var take = (int)Math.Min(totalLength - written, (_runs[index].Count * _bytesPerCluster) - inside);

        return ((_runs[index].Cluster * _bytesPerCluster) + inside, take);
    }

    private int Find(long position)
    {
        var index = Array.BinarySearch(_starts, position);

        return index >= 0 ? index : ~index - 1;
    }
}
