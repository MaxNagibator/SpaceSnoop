using SpaceSnoop.Core;
using SpaceSnoop.Core.Mft;
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.InteropServices;

namespace SpaceSnoop.Tests;

[TestFixture]
public class MftBitmapTests
{
    private const char Letter = 'T';
    private const int BytesPerSector = 512;
    private const int SectorsPerCluster = 8;
    private const int ClusterSize = BytesPerSector * SectorsPerCluster;
    private const int RecordSize = 1024;
    private const int FirstCluster = 4;

    public enum CorruptBitmapKind
    {
        None = 0,
        OversizedResident = 1,
        TruncatedNonResidentRuns = 2,
        NonResidentSizeTooLarge = 3,
        RunOutsidePartition = 4,
        LowResidentOffset = 5,
    }

    [TestCase(1, TestName = "ResidentBitmap_SingleThread_SkipsMultiChunkZeroGapAndZerosSkippedSlots")]
    [TestCase(4, TestName = "ResidentBitmap_MultiThread_SkipsMultiChunkZeroGapAndZerosSkippedSlots")]
    public void ResidentBitmap_SkipsZeroGapsAndCoalescesSingleChunkGap(int threads)
    {
        const int records = 5120;
        var bitmap = new byte[records / 8];
        SetBit(bitmap, 0);
        SetBit(bitmap, MftLayout.RootRecord);
        SetBit(bitmap, 16);

        for (var chunk = 3; chunk <= 73; chunk++)
        {
            SetBit(bitmap, chunk * 64);
        }

        SetBit(bitmap, 4700);
        SetBit(bitmap, 4870);
        SetBit(bitmap, 5050);

        var image = BuildImageWithCustomSelf(
            records,
            (self, _) => self.Resident(MftLayout.AttributeBitmap, bitmap),
            x =>
            {
                x[MftLayout.RootRecord] = MakeDir(MftLayout.RootRecord, ".");
                x[16] = MakeFile(MftLayout.RootRecord, "chunk0.bin", 100);
                x[100] = MakeFile(MftLayout.RootRecord, "skipped-in-2chunk-gap-a.bin", 555);
                x[150] = MakeFile(MftLayout.RootRecord, "skipped-in-2chunk-gap-b.bin", 666);
                x[4700] = MakeFile(MftLayout.RootRecord, "chunk73.bin", 200);
                x[4750] = MakeFile(MftLayout.RootRecord, "skipped-in-tail-gap.bin", 777);
                x[4950] = MakeFile(MftLayout.RootRecord, "ghost-in-1chunk-gap.bin", 999);
                x[5050] = MakeFile(MftLayout.RootRecord, "chunk78.bin", 300);
            });

        var readOffsets = new List<long>();
        var volume = new OffsetRecordingVolume(image, readOffsets);
        var progress = new ScanProgress();

        var table = MftReader.Read(volume, Letter, threads, 4 * 1024 * 1024, progress, CancellationToken.None);

        var mftBaseOffset = FirstCluster * (long)ClusterSize;
        var skippedHeadStart = mftBaseOffset + (64L * RecordSize);
        var skippedHeadEnd = mftBaseOffset + (192L * RecordSize);
        var skippedTailStart = mftBaseOffset + (4736L * RecordSize);
        var skippedTailEnd = mftBaseOffset + (4864L * RecordSize);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readOffsets.Any(x => x >= skippedHeadStart && x < skippedHeadEnd), Is.False);
            Assert.That(readOffsets.Any(x => x >= skippedTailStart && x < skippedTailEnd), Is.False);
            Assert.That(volume.AsyncReads, threads == 1 ? Is.GreaterThan(1) : Is.Zero);
            Assert.That(table.Entries, Has.Length.EqualTo(records));
            Assert.That(table.Entries[100].Present, Is.False);
            Assert.That(table.Entries[100].Exists, Is.False);
            Assert.That(table.Entries[100].Size, Is.Zero);
            Assert.That(table.Entries[100].NameId, Is.Zero);
            Assert.That(table.Entries[150].Present, Is.False);
            Assert.That(table.Entries[4750].Present, Is.False);
            Assert.That(table.GetName(16), Is.EqualTo("chunk0.bin"));
            Assert.That(table.Entries[16].Size, Is.EqualTo(100));
            Assert.That(table.GetName(4700), Is.EqualTo("chunk73.bin"));
            Assert.That(table.Entries[4700].Size, Is.EqualTo(200));
            Assert.That(table.GetName(4950), Is.EqualTo("ghost-in-1chunk-gap.bin"));
            Assert.That(table.GetName(5050), Is.EqualTo("chunk78.bin"));
            Assert.That(table.Entries[5050].Size, Is.EqualTo(300));
            Assert.That(table.Statistics.RecordsScanned, Is.EqualTo(records));
            Assert.That(table.Statistics.Damaged, Is.Zero);
        }
    }

    [Test]
    public void NonResidentBitmap_RealUnbufferedFileVolume_SkipsZeroRangesAndMatchesTotals()
    {
        const int records = 320;
        var bitmap = new byte[records / 8];
        SetBit(bitmap, 0);
        SetBit(bitmap, MftLayout.RootRecord);
        SetBit(bitmap, 20);
        SetBit(bitmap, 260);

        var mftClusters = ((records * (long)RecordSize) + ClusterSize - 1) / ClusterSize;
        var bitmapCluster = FirstCluster + mftClusters + 4;

        var image = BuildImageWithCustomSelf(
            records,
            (self, img) =>
            {
                bitmap.CopyTo(img.AsSpan((int)(bitmapCluster * ClusterSize)));
                self.NonResident(MftLayout.AttributeBitmap, bitmap.Length, 0, EncodeRuns([new(bitmapCluster, 1)]));
            },
            builder =>
            {
                builder[MftLayout.RootRecord] = MakeDir(MftLayout.RootRecord, ".");
                builder[20] = MakeFile(MftLayout.RootRecord, "active-head.bin", 1200);
                builder[140] = MakeFile(MftLayout.RootRecord, "unmarked-middle.bin", 7777);
                builder[260] = MakeFile(MftLayout.RootRecord, "active-tail.bin", 2300);
            });

        using var file = new MftImageFile(image);
        using var volume = MftFileVolume.Open(file.Path, "T:");
        var scanner = new MftScanner();
        var result = scanner.Calculate(volume, new DirectoryInfo(@"T:\"), Letter, 4, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.IsComplete, Is.True);
            Assert.That(result.Root.TotalFileCount, Is.EqualTo(2));
            Assert.That(result.Root.TotalSize, Is.EqualTo(3500));
            Assert.That(result.DamagedRecords, Is.Zero);
        }
    }

    [TestCase(false, TestName = "AttributeListBitmap_SingleExtentInExtensionRecord_SkipsZeroRanges")]
    [TestCase(true, TestName = "AttributeListBitmap_SplitAcrossBaseAndExtensionRecord_SkipsZeroRanges")]
    public void AttributeListBitmap_ReadsAndSkipsZeroRanges(bool splitAcrossTwoClusters)
    {
        const int records = 256;
        var bitmap = new byte[ClusterSize + (records / 8)];
        SetBit(bitmap, 0);
        SetBit(bitmap, MftLayout.RootRecord);
        SetBit(bitmap, 20);
        SetBit(bitmap, 220);

        var mftClusters = ((records * (long)RecordSize) + ClusterSize - 1) / ClusterSize;
        var bitmapCluster0 = FirstCluster + mftClusters + 4;
        var bitmapCluster1 = bitmapCluster0 + 2;
        const int bitmapExtRecord0 = 10;
        const int bitmapExtRecord1 = 11;

        var image = BuildImageWithCustomSelf(
            records,
            (self, img) =>
            {
                if (!splitAcrossTwoClusters)
                {
                    var ext = new CustomRecordBuilder(RecordSize, BytesPerSector)
                        .ExtensionOf(0)
                        .NonResident(MftLayout.AttributeBitmap, bitmap.Length, 0, EncodeRuns([new(bitmapCluster0, 2)]));
                    WriteLogical(img, bitmapExtRecord0 * (long)RecordSize, ext.Build(), [new(FirstCluster, mftClusters)]);
                    bitmap.AsSpan(0, records / 8).CopyTo(img.AsSpan((int)(bitmapCluster0 * ClusterSize)));

                    self.AttributeList(
                        new(MftLayout.AttributeData, 0, 0),
                        new(MftLayout.AttributeBitmap, 0, bitmapExtRecord0));
                }
                else
                {
                    bitmap.AsSpan(0, ClusterSize).CopyTo(img.AsSpan((int)(bitmapCluster0 * ClusterSize)));
                    bitmap.AsSpan(ClusterSize, records / 8).CopyTo(img.AsSpan((int)(bitmapCluster1 * ClusterSize)));

                    var ext = new CustomRecordBuilder(RecordSize, BytesPerSector)
                        .ExtensionOf(0)
                        .NonResident(MftLayout.AttributeBitmap, 0, 1, EncodeRuns([new(bitmapCluster1, 1)]));
                    WriteLogical(img, bitmapExtRecord1 * (long)RecordSize, ext.Build(), [new(FirstCluster, mftClusters)]);

                    self.AttributeList(
                            new(MftLayout.AttributeData, 0, 0),
                            new(MftLayout.AttributeBitmap, 0, 0),
                            new(MftLayout.AttributeBitmap, 1, bitmapExtRecord1))
                        .NonResident(MftLayout.AttributeBitmap, records / 8, 0, EncodeRuns([new(bitmapCluster0, 1)]));
                }
            },
            builder =>
            {
                builder[MftLayout.RootRecord] = MakeDir(MftLayout.RootRecord, ".");
                builder[20] = MakeFile(MftLayout.RootRecord, "head.bin", 100);
                builder[100] = MakeFile(MftLayout.RootRecord, "skipped.bin", 888);
                builder[220] = MakeFile(MftLayout.RootRecord, "tail.bin", 400);
            });

        var readOffsets = new List<long>();
        var table = MftReader.Read(new OffsetRecordingVolume(image, readOffsets), Letter, 2, 4096, null, CancellationToken.None);

        var mftBaseOffset = FirstCluster * (long)ClusterSize;
        var skippedStart = mftBaseOffset + (64L * RecordSize);
        var skippedEnd = mftBaseOffset + (128L * RecordSize);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readOffsets.Any(offset => offset >= skippedStart && offset < skippedEnd), Is.False);
            Assert.That(table.Entries[100].Present, Is.False);
            Assert.That(table.GetName(20), Is.EqualTo("head.bin"));
            Assert.That(table.GetName(220), Is.EqualTo("tail.bin"));
            Assert.That(table.Statistics.RecordsScanned, Is.EqualTo(records));
        }
    }

    [Test]
    public void ShortBitmap_TreatsTailBeyondBitmapLengthAsActive()
    {
        const int records = 256;
        var shortBitmap = new byte[24];
        SetBit(shortBitmap, 0);
        SetBit(shortBitmap, MftLayout.RootRecord);
        SetBit(shortBitmap, 20);

        var image = BuildImageWithCustomSelf(
            records,
            (self, _) => self.Resident(MftLayout.AttributeBitmap, shortBitmap),
            x =>
            {
                x[MftLayout.RootRecord] = MakeDir(MftLayout.RootRecord, ".");
                x[20] = MakeFile(MftLayout.RootRecord, "head.bin", 111);
                x[90] = MakeFile(MftLayout.RootRecord, "skipped-in-bitmap.bin", 999);
                x[200] = MakeFile(MftLayout.RootRecord, "tail-beyond-bitmap.bin", 222);
            });

        var readOffsets = new List<long>();
        var table = MftReader.Read(new OffsetRecordingVolume(image, readOffsets), Letter, 2, 4096, null, CancellationToken.None);

        var mftBaseOffset = FirstCluster * (long)ClusterSize;
        var skippedStart = mftBaseOffset + (64L * RecordSize);
        var skippedEnd = mftBaseOffset + (192L * RecordSize);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(readOffsets.Any(x => x >= skippedStart && x < skippedEnd), Is.False);
            Assert.That(table.Entries[90].Present, Is.False);
            Assert.That(table.GetName(20), Is.EqualTo("head.bin"));
            Assert.That(table.GetName(200), Is.EqualTo("tail-beyond-bitmap.bin"));
            Assert.That(table.Entries[200].Size, Is.EqualTo(222));
            Assert.That(table.Statistics.RecordsScanned, Is.EqualTo(records));
        }
    }

    [TestCase(CorruptBitmapKind.OversizedResident, TestName = "CorruptBitmap_OversizedResident_FallsBackToFullRead")]
    [TestCase(CorruptBitmapKind.TruncatedNonResidentRuns, TestName = "CorruptBitmap_TruncatedRuns_FallsBackToFullRead")]
    [TestCase(CorruptBitmapKind.NonResidentSizeTooLarge, TestName = "CorruptBitmap_HugeRealSize_FallsBackToFullRead")]
    [TestCase(CorruptBitmapKind.RunOutsidePartition, TestName = "CorruptBitmap_OutOfPartitionRun_FallsBackToFullRead")]
    [TestCase(CorruptBitmapKind.LowResidentOffset, TestName = "CorruptBitmap_LowResidentOffset_FallsBackToFullRead")]
    public void CorruptOrOutOfPartitionBitmap_FallsBackSilentlyToFullRead(CorruptBitmapKind kind)
    {
        const int records = 128;
        var mftClusters = ((records * (long)RecordSize) + ClusterSize - 1) / ClusterSize;
        var validBitmapCluster = FirstCluster + mftClusters + 4;
        var outOfPartitionCluster = validBitmapCluster + 100;

        var image = BuildImageWithCustomSelf(
            records,
            (self, _) =>
            {
                switch (kind)
                {
                    case CorruptBitmapKind.OversizedResident:
                        self.OversizedResident(MftLayout.AttributeBitmap, 8192);
                        break;
                    case CorruptBitmapKind.TruncatedNonResidentRuns:
                        self.NonResident(MftLayout.AttributeBitmap, 16, 0, [0x44, 0x01, 0x00, 0x00, 0x00]);
                        break;
                    case CorruptBitmapKind.NonResidentSizeTooLarge:
                        self.NonResident(MftLayout.AttributeBitmap, 100_000_000_000L, 0, EncodeRuns([new(validBitmapCluster, 1)]));
                        break;
                    case CorruptBitmapKind.RunOutsidePartition:
                        self.NonResident(MftLayout.AttributeBitmap, 16, 0, EncodeRuns([new(outOfPartitionCluster, 1)]));
                        break;
                    case CorruptBitmapKind.LowResidentOffset:
                        self.ResidentWithValueOffset(MftLayout.AttributeBitmap, valueOffset: 0, declaredValueBytes: (uint)(records / 8));
                        break;
                }
            },
            builder =>
            {
                builder[MftLayout.RootRecord] = MakeDir(MftLayout.RootRecord, ".");
                builder[20] = MakeFile(MftLayout.RootRecord, "first.bin", 100);
                builder[90] = MakeFile(MftLayout.RootRecord, "second.bin", 250);
            });

        var partitionExtentLength = kind == CorruptBitmapKind.RunOutsidePartition
            ? (validBitmapCluster + 8) * (long)ClusterSize
            : (long?)null;

        var table = MftReader.Read(
            new MftMemoryVolume(image),
            Letter,
            2,
            4096,
            null,
            prefetchedBoot: null,
            partitionExtentLength,
            CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.GetName(20), Is.EqualTo("first.bin"));
            Assert.That(table.GetName(90), Is.EqualTo("second.bin"));
            Assert.That(table.Entries[90].Size, Is.EqualTo(250));
            Assert.That(table.Statistics.RecordsScanned, Is.EqualTo(records));
            Assert.That(table.Statistics.Damaged, Is.Zero);
        }
    }

    [TestCase((ushort)2, 0, (ushort)1, TestName = "AttributeListBitmap_StaleExtensionSequence_FallsBackToFullRead")]
    [TestCase((ushort)1, 42, (ushort)1, TestName = "AttributeListBitmap_ForeignBaseRecordNumber_FallsBackToFullRead")]
    [TestCase((ushort)1, 0, (ushort)2, TestName = "AttributeListBitmap_ForeignBaseRecordSequence_FallsBackToFullRead")]
    public void AttributeListBitmap_InvalidExtensionOwnershipOrSequence_FallsBackToFullRead(
        ushort extensionSequence,
        int baseRecord,
        ushort baseSequence)
    {
        const int records = 256;
        var bitmap = new byte[records / 8];
        SetBit(bitmap, 0);
        SetBit(bitmap, MftLayout.RootRecord);
        SetBit(bitmap, 20);
        SetBit(bitmap, 220);

        var mftClusters = ((records * (long)RecordSize) + ClusterSize - 1) / ClusterSize;
        var bitmapCluster = FirstCluster + mftClusters + 4;
        const int bitmapExtRecord = 10;

        var image = BuildImageWithCustomSelf(
            records,
            (self, img) =>
            {
                var ext = new CustomRecordBuilder(RecordSize, BytesPerSector)
                    .WithSequence(extensionSequence)
                    .ExtensionOf(baseRecord, baseSequence)
                    .NonResident(MftLayout.AttributeBitmap, bitmap.Length, 0, EncodeRuns([new(bitmapCluster, 1)]));
                WriteLogical(img, bitmapExtRecord * (long)RecordSize, ext.Build(), [new(FirstCluster, mftClusters)]);
                bitmap.CopyTo(img.AsSpan((int)(bitmapCluster * ClusterSize)));

                self.AttributeList(
                    new(MftLayout.AttributeData, 0, 0),
                    new(MftLayout.AttributeBitmap, 0, bitmapExtRecord));
            },
            builder =>
            {
                builder[MftLayout.RootRecord] = MakeDir(MftLayout.RootRecord, ".");
                builder[20] = MakeFile(MftLayout.RootRecord, "head.bin", 100);
                builder[100] = MakeFile(MftLayout.RootRecord, "unmarked-in-stale-bitmap.bin", 888);
                builder[220] = MakeFile(MftLayout.RootRecord, "tail.bin", 400);
            });

        var table = MftReader.Read(new MftMemoryVolume(image), Letter, 2, 4096, null, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(table.Entries[100].Present, Is.True);
            Assert.That(table.GetName(100), Is.EqualTo("unmarked-in-stale-bitmap.bin"));
            Assert.That(table.Entries[100].Size, Is.EqualTo(888));
            Assert.That(table.GetName(20), Is.EqualTo("head.bin"));
            Assert.That(table.GetName(220), Is.EqualTo("tail.bin"));
            Assert.That(table.Statistics.RecordsScanned, Is.EqualTo(records));
        }
    }

    private static byte[] BuildImageWithCustomSelf(
        int records,
        Action<CustomRecordBuilder, byte[]> configureSelfBitmap,
        Action<Dictionary<int, byte[]>> configureRecords)
    {
        var mftClusters = ((records * (long)RecordSize) + ClusterSize - 1) / ClusterSize;
        var runs = new List<MftRun> { new(FirstCluster, mftClusters) };
        var extraClusters = 16L;
        var image = new byte[(FirstCluster + mftClusters + extraClusters) * ClusterSize];

        "NTFS    "u8.CopyTo(image.AsSpan(3));
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(0x0B), BytesPerSector);
        image[0x0D] = SectorsPerCluster;
        BinaryPrimitives.WriteInt64LittleEndian(image.AsSpan(0x30), FirstCluster);
        image[0x40] = unchecked((byte)(sbyte)-BitOperations.Log2(RecordSize));

        var self = new CustomRecordBuilder(RecordSize, BytesPerSector)
            .FileName(MftLayout.RootRecord, 1, "$MFT")
            .NonResident(MftLayout.AttributeData, records * (long)RecordSize, 0, EncodeRuns(runs));

        configureSelfBitmap(self, image);
        WriteLogical(image, 0, self.Build(), runs);

        var extraRecords = new Dictionary<int, byte[]>();
        configureRecords(extraRecords);

        foreach (var (index, record) in extraRecords)
        {
            WriteLogical(image, index * (long)RecordSize, record, runs);
        }

        return image;
    }

    private static byte[] MakeDir(int parent, string name)
    {
        return new MftRecordBuilder(RecordSize, BytesPerSector)
            .AsDirectory()
            .FileName(parent, 1, name)
            .Build();
    }

    private static byte[] MakeFile(int parent, string name, long size)
    {
        return new MftRecordBuilder(RecordSize, BytesPerSector)
            .FileName(parent, 1, name)
            .ResidentData((int)Math.Min(size, 64))
            .Build() is var _ && size > 64
            ? new MftRecordBuilder(RecordSize, BytesPerSector).FileName(parent, 1, name).NonResidentData(size).Build()
            : new MftRecordBuilder(RecordSize, BytesPerSector).FileName(parent, 1, name).ResidentData((int)size).Build();
    }

    private static void SetBit(byte[] bitmap, int recordIndex)
    {
        bitmap[recordIndex >> 3] |= (byte)(1 << (recordIndex & 7));
    }

    private static byte[] EncodeRuns(List<MftRun> runs)
    {
        var data = new List<byte>();
        long previous = 0;

        foreach (var run in runs)
        {
            data.Add(0x44);
            data.AddRange(BitConverter.GetBytes((int)run.Count));
            data.AddRange(BitConverter.GetBytes((int)(run.Cluster - previous)));
            previous = run.Cluster;
        }

        data.Add(0);
        return [.. data];
    }

    private static void WriteLogical(byte[] image, long logical, ReadOnlySpan<byte> data, List<MftRun> runs)
    {
        var position = 0L;

        foreach (var run in runs)
        {
            var runBytes = run.Count * ClusterSize;
            var from = Math.Max(logical, position);
            var to = Math.Min(logical + data.Length, position + runBytes);

            if (from < to)
            {
                var source = data.Slice((int)(from - logical), (int)(to - from));
                source.CopyTo(image.AsSpan((int)((run.Cluster * ClusterSize) + (from - position))));
            }

            position += runBytes;
        }
    }

    private sealed class OffsetRecordingVolume(byte[] image, List<long> offsets) : IMftVolume
    {
        private readonly MftMemoryVolume _inner = new(image);
        private readonly Lock _gate = new();
        private int _asyncReads;

        public int AsyncReads => Volatile.Read(ref _asyncReads);

        public void ReadAt(long offset, Span<byte> buffer)
        {
            lock (_gate)
            {
                offsets.Add(offset);
            }

            _inner.ReadAt(offset, buffer);
        }

        public ValueTask ReadAtAsync(long offset, Memory<byte> buffer, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            Interlocked.Increment(ref _asyncReads);
            ReadAt(offset, buffer.Span);
            return ValueTask.CompletedTask;
        }

        public void Dispose()
        {
        }
    }

    private sealed class CustomRecordBuilder(int size, int bytesPerSector)
    {
        private const int UpdateSequenceOffset = 0x30;
        private const int ResidentValueOffset = 0x18;
        private const int NonResidentHeaderBytes = 0x40;

        private readonly byte[] _record = new byte[size];
        private int _position = Align(UpdateSequenceOffset + (((size / bytesPerSector) + 1) * 2));
        private long _baseRecord;
        private ushort _baseSequence;
        private ushort _sequence = 1;

        public CustomRecordBuilder WithSequence(ushort sequence)
        {
            _sequence = sequence;
            return this;
        }

        public CustomRecordBuilder ExtensionOf(int record, ushort sequence = 1)
        {
            _baseRecord = record;
            _baseSequence = sequence;
            return this;
        }

        public CustomRecordBuilder FileName(int parent, ushort parentSequence, string name)
        {
            var value = new byte[0x42 + (name.Length * 2)];
            var reference = ((ulong)parent & MftLayout.ReferenceMask) | ((ulong)parentSequence << MftLayout.ReferenceMaskBits);
            BinaryPrimitives.WriteUInt64LittleEndian(value, reference);
            value[0x40] = (byte)name.Length;
            value[0x41] = 1;
            MemoryMarshal.Cast<char, byte>(name).CopyTo(value.AsSpan(0x42));
            return Resident(MftLayout.AttributeFileName, value);
        }

        public CustomRecordBuilder AttributeList(params MftListEntry[] entries)
        {
            return Resident(MftLayout.AttributeList, MftRecordBuilder.BuildAttributeList(entries));
        }

        public CustomRecordBuilder Resident(uint type, ReadOnlySpan<byte> value)
        {
            var length = Align(ResidentValueOffset + value.Length);
            var attribute = _record.AsSpan(_position, length);

            BinaryPrimitives.WriteUInt32LittleEndian(attribute, type);
            BinaryPrimitives.WriteUInt32LittleEndian(attribute[4..], (uint)length);
            BinaryPrimitives.WriteUInt32LittleEndian(attribute[0x10..], (uint)value.Length);
            BinaryPrimitives.WriteUInt16LittleEndian(attribute[0x14..], ResidentValueOffset);
            value.CopyTo(attribute[ResidentValueOffset..]);

            _position += length;
            return this;
        }

        public void OversizedResident(uint type, uint declaredValueBytes)
        {
            ResidentWithValueOffset(type, ResidentValueOffset, declaredValueBytes);
        }

        public void ResidentWithValueOffset(uint type, ushort valueOffset, uint declaredValueBytes)
        {
            var length = Align(ResidentValueOffset);
            var attribute = _record.AsSpan(_position, length);

            BinaryPrimitives.WriteUInt32LittleEndian(attribute, type);
            BinaryPrimitives.WriteUInt32LittleEndian(attribute[4..], (uint)length);
            BinaryPrimitives.WriteUInt32LittleEndian(attribute[0x10..], declaredValueBytes);
            BinaryPrimitives.WriteUInt16LittleEndian(attribute[0x14..], valueOffset);

            _position += length;
        }

        public CustomRecordBuilder NonResident(uint type, long realSize, long startVcn, ReadOnlySpan<byte> runs)
        {
            var length = Align(NonResidentHeaderBytes + runs.Length);
            var attribute = _record.AsSpan(_position, length);

            BinaryPrimitives.WriteUInt32LittleEndian(attribute, type);
            BinaryPrimitives.WriteUInt32LittleEndian(attribute[4..], (uint)length);
            attribute[0x08] = 1;
            BinaryPrimitives.WriteInt64LittleEndian(attribute[0x10..], startVcn);
            BinaryPrimitives.WriteUInt16LittleEndian(attribute[0x20..], NonResidentHeaderBytes);
            BinaryPrimitives.WriteInt64LittleEndian(attribute[0x30..], realSize);
            runs.CopyTo(attribute[NonResidentHeaderBytes..]);

            _position += length;
            return this;
        }

        public byte[] Build()
        {
            var record = (byte[])_record.Clone();
            "FILE"u8.CopyTo(record);

            var count = (ushort)((record.Length / bytesPerSector) + 1);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), UpdateSequenceOffset);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6), count);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(MftLayout.RecordSequenceOffset), _sequence);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x14), (ushort)Align(UpdateSequenceOffset + (count * 2)));
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(0x16), MftLayout.RecordInUse);
            var baseRef = ((ulong)_baseRecord & MftLayout.ReferenceMask) | ((ulong)_baseSequence << MftLayout.ReferenceMaskBits);
            BinaryPrimitives.WriteUInt64LittleEndian(record.AsSpan(0x20), baseRef);

            if ((_position + 4) <= record.Length)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(_position), MftLayout.AttributeEnd);
            }

            var signature = record.AsSpan(UpdateSequenceOffset, 2);
            signature[0] = 0x0B;
            signature[1] = 0xAD;

            for (var sector = 1; sector < count; sector++)
            {
                var tail = record.AsSpan((sector * bytesPerSector) - 2, 2);
                tail.CopyTo(record.AsSpan(UpdateSequenceOffset + (sector * 2)));
                signature.CopyTo(tail);
            }

            return record;
        }

        private static int Align(int value)
        {
            return (value + 7) & ~7;
        }
    }
}
