using SpaceSnoop.Core;
using SpaceSnoop.Core.Domain;
using SpaceSnoop.Core.Mft;
using System.Runtime.CompilerServices;

namespace SpaceSnoop.Tests;

[TestFixture]
public class MftUsnIndexTests
{
    private const uint DataExtendReason = 0x0000_0002u;
    private const uint FileCreateReason = 0x0000_0100u;
    private const uint FileDeleteReason = 0x0000_0200u;
    private const uint HardlinkChangeReason = 0x0001_0000u;
    private const uint RenameNewNameReason = 0x0000_2000u;
    private const uint CloseReason = 0x8000_0000u;

    [TestCase(0)]
    [TestCase(100)]
    [TestCase(1000)]
    public void TryRefresh_AppliesZeroHundredAndThousandDeltasAccurately(int fileCount)
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "seed.bin").ResidentData(100))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 0xAA55u, firstUsn: 0, nextUsn: 1000);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(cold.UsedUsn, Is.False);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        var expectedAddedBytes = 0L;

        for (var i = 0; i < fileCount; i++)
        {
            var rec = 30 + i;
            var size = 50L + i;
            expectedAddedBytes += size;
            source.SetRecord(
                rec,
                new MftUsnRecord
                {
                    Exists = true,
                    Sequence = 1,
                    PrimaryParent = 20,
                    PrimaryParentSequence = 1,
                    PrimaryName = $"f_{i:D4}.bin",
                    Size = size,
                    SizeKnown = true,
                    TotalNameCount = 1,
                });
            source.QueueEvent(MakeFrn(rec, 1), FileCreateReason | CloseReason);
        }

        source.AdvanceUsn(2000);
        var warm = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(warm.UsedUsn, Is.True);
            Assert.That(warm.Root.TotalSize, Is.EqualTo(100 + expectedAddedBytes));
            Assert.That(warm.Root.TotalFileCount, Is.EqualTo(1 + fileCount));
            Assert.That(warm.Root.TotalDirectoryCount, Is.EqualTo(1));
            Assert.That(source.ReadDeltaCalls, Is.EqualTo(new[] { (100UL, 1000L), (100UL, 1000L) }));
        }

        source.AdvanceUsn(2500);
        var warm2 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(warm2.UsedUsn, Is.True);
            Assert.That(source.ReadDeltaCalls, Is.EqualTo(new[] { (100UL, 1000L), (100UL, 1000L), (100UL, 2000L) }));
        }
    }

    [Test]
    public void TryRefresh_NestedDirectoryCreationAndSameBatchParentChildDeleteAvoidDoubleSubtraction()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Anchor"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "keep.bin").ResidentData(500))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        source.SetRecord(
            32,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = 31,
                PrimaryParentSequence = 1,
                PrimaryName = "Level2",
            });
        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = 30,
                PrimaryParentSequence = 1,
                PrimaryName = "Level1",
            });
        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "NewRoot",
            });
        source.SetRecord(
            33,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 32,
                PrimaryParentSequence = 1,
                PrimaryName = "nested.bin",
                Size = 1234,
                SizeKnown = true,
                TotalNameCount = 1,
            });

        source.QueueEvent(MakeFrn(32, 1), FileCreateReason | CloseReason);
        source.QueueEvent(MakeFrn(33, 1), FileCreateReason | CloseReason);
        source.QueueEvent(MakeFrn(31, 1), FileCreateReason | CloseReason);
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(200);

        var afterCreate = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterCreate.Root.TotalSize, Is.EqualTo(1734));
            Assert.That(afterCreate.Root.TotalFileCount, Is.EqualTo(2));
            Assert.That(afterCreate.Root.TotalDirectoryCount, Is.EqualTo(4));
        }

        source.RemoveRecord(30);
        source.RemoveRecord(31);
        source.RemoveRecord(32);
        source.RemoveRecord(33);
        source.QueueEvent(MakeFrn(30, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(31, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(32, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(33, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        var afterDelete = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterDelete.Root.TotalSize, Is.EqualTo(500));
            Assert.That(afterDelete.Root.TotalFileCount, Is.EqualTo(1));
            Assert.That(afterDelete.Root.TotalDirectoryCount, Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_DirectoryMovePreservesSubtreeTotalsAndCanonicalFacade()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Src"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Dst"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(20, 1, "Branch"))
            .Record(23, new MftRecordBuilder().FileName(22, 1, "payload.bin").NonResidentData(4096))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var srcNode = cold.Root.SubDirectories.Single(static x => x.Name == "Src");
        var dstNode = cold.Root.SubDirectories.Single(static x => x.Name == "Dst");
        var branchNode = srcNode.SubDirectories.Single();

        source.SetRecord(
            22,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = 21,
                PrimaryParentSequence = 1,
                PrimaryName = "BranchMoved",
            });
        source.QueueEvent(MakeFrn(22, 1), RenameNewNameReason | CloseReason);
        source.AdvanceUsn(200);

        var warm = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(warm.UsedUsn, Is.True);
            Assert.That(srcNode.TotalSize, Is.Zero);
            Assert.That(srcNode.TotalFileCount, Is.Zero);
            Assert.That(srcNode.TotalDirectoryCount, Is.Zero);
            Assert.That(dstNode.TotalSize, Is.EqualTo(4096));
            Assert.That(dstNode.TotalFileCount, Is.EqualTo(1));
            Assert.That(dstNode.TotalDirectoryCount, Is.EqualTo(1));
            Assert.That(ReferenceEquals(dstNode.SubDirectories.Single(), branchNode), Is.True);
            Assert.That(branchNode.Name, Is.EqualTo("BranchMoved"));
            Assert.That(branchNode.AbsolutePath, Is.EqualTo(@"T:\Dst\BranchMoved"));
        }
    }

    [Test]
    public void TryRefresh_HardlinksDeduplicateAndSurviveUntilLastLinkDeleted()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Links"))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var dir = cold.Root.SubDirectories.Single();

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "a.bin",
                Size = 10_000,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(200);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(dir.TotalSize, Is.EqualTo(10_000));
        Assert.That(dir.TotalFileCount, Is.EqualTo(1));

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "a.bin",
                Alternates = [new MftUsnNameEntry(20, 1, "b.bin", 1)],
                Size = 10_000,
                SizeKnown = true,
                TotalNameCount = 2,
            });
        source.QueueEvent(MakeFrn(30, 1), HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(300);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(dir.TotalSize, Is.EqualTo(10_000));
        Assert.That(dir.TotalFileCount, Is.EqualTo(1));

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "b.bin",
                Size = 10_000,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(30, 1), HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(400);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dir.TotalSize, Is.EqualTo(10_000));
            Assert.That(dir.TotalFileCount, Is.EqualTo(1));
            Assert.That(dir.Files.Single().Name, Is.EqualTo("b.bin"));
        }

        source.RemoveRecord(30);
        source.QueueEvent(MakeFrn(30, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(500);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(dir.TotalSize, Is.Zero);
        Assert.That(dir.TotalFileCount, Is.Zero);
    }

    [Test]
    public void TryRefresh_OpenDirtyFrnsQueriesLiveSizeUntilClose()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Logs"))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var dir = cold.Root.SubDirectories.Single();

        var frn = MakeFrn(30, 1);
        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "app.log",
                Size = 4096,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.SetLiveSize(frn, 4096);
        source.QueueEvent(frn, FileCreateReason | DataExtendReason);
        source.AdvanceUsn(200);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(dir.TotalSize, Is.EqualTo(4096));

        source.SetLiveSize(frn, 4096 + 1_048_576);
        source.AdvanceUsn(250);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(dir.TotalSize, Is.EqualTo(4096 + 1_048_576));

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "app.log",
                Size = 4096 + 1_048_576,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.RemoveLiveSize(frn);
        source.QueueEvent(frn, CloseReason);
        source.AdvanceUsn(300);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(dir.TotalSize, Is.EqualTo(4096 + 1_048_576));
    }

    [Test]
    public void TryRefresh_IsIdempotentWithUiRemoveAndAddFileAndResolvesSubdirectory()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Alpha"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(20, 1, "Inner"))
            .Record(22, new MftRecordBuilder().FileName(21, 1, "dead.bin").ResidentData(200))
            .Record(23, new MftRecordBuilder().FileName(20, 1, "keep.bin").ResidentData(300))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var alpha = cold.Root.SubDirectories.Single();
        var inner = alpha.SubDirectories.Single();
        var deadFile = inner.Files.Single();

        inner.Remove(deadFile);
        _ = alpha.AddFile("archive.zip", 150, DateTime.Now, DateTime.Now);
        alpha.Remove(inner);

        Assert.That(cold.Root.TotalSize, Is.EqualTo(450));

        source.RemoveRecord(22);
        source.RemoveRecord(21);
        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "archive.zip",
                Size = 150,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(200);

        var subResult = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Alpha"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(subResult.UsedUsn, Is.True);
            Assert.That(subResult.Root.AbsolutePath, Is.EqualTo(@"T:\Alpha"));
            Assert.That(subResult.Root.TotalSize, Is.EqualTo(450));
            Assert.That(subResult.Root.TotalFileCount, Is.EqualTo(2));
            Assert.That(subResult.Root.TotalDirectoryCount, Is.Zero);
            Assert.That(cold.Root.TotalSize, Is.EqualTo(450));
        }
    }

    [TestCase(1, 1181)]
    [TestCase(2, 87)]
    [TestCase(3, 1179)]
    public void TryRefresh_FallsBackToFullScanOnUsnErrors(int rawErrorKind, int win32Error)
    {
        var errorKind = (MftUsnErrorKind)rawErrorKind;
        var image = BuildSimpleImage();
        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        source.ReadError = (errorKind, win32Error);
        var fallback = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(fallback.UsedUsn, Is.False);
        Assert.That(fallback.Root.TotalSize, Is.EqualTo(123));
    }

    [Test]
    public void TryRefresh_FallsBackOnJournalIdFirstUsnSerialDeltaThresholdAndEvictsLruAndInvalidate()
    {
        var image = BuildSimpleImage();
        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source, maxDeltaRecords: 3);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        source.JournalId = 200UL;
        var r1 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(r1.UsedUsn, Is.False);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        source.AdvanceUsn(600);
        source.FirstUsn = 500;
        var r2 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(r2.UsedUsn, Is.False);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        source.VolumeSerial = 999u;
        var r3 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(r3.UsedUsn, Is.False);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        for (var i = 0; i < 4; i++)
        {
            source.QueueEvent(MakeFrn(30 + i, 1), FileCreateReason | CloseReason);
        }

        source.AdvanceUsn(700);
        var r4 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(r4.UsedUsn, Is.False);

        scanner.InvalidateUsnCache(@"T:\");
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.False);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"U:\"), 'U', 2, 4096, null);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"V:\"), 'V', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.False);
            Assert.That(scanner.HasUsnCacheFor(@"U:\"), Is.True);
            Assert.That(scanner.HasUsnCacheFor(@"V:\"), Is.True);
        }

        scanner.InvalidateUsnCache();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(scanner.HasUsnCacheFor(@"U:\"), Is.False);
            Assert.That(scanner.HasUsnCacheFor(@"V:\"), Is.False);
        }
    }

    [Test]
    public void TryRefresh_SingleDirectoryFiveThousandFilesCreateModifyAndDeleteUsesO1SwapAndBatchIndex()
    {
        const int count = 5000;
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Bulk"))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var bulk = cold.Root.SubDirectories.Single();

        var expectedSize = 0L;

        for (var i = 0; i < count; i++)
        {
            var rec = 30 + i;
            var size = 100L + i;
            expectedSize += size;
            source.SetRecord(
                rec,
                new MftUsnRecord
                {
                    Exists = true,
                    Sequence = 1,
                    PrimaryParent = 20,
                    PrimaryParentSequence = 1,
                    PrimaryName = $"bulk_{i:D4}.bin",
                    Size = size,
                    SizeKnown = true,
                    TotalNameCount = 1,
                });
            source.QueueEvent(MakeFrn(rec, 1), FileCreateReason | CloseReason);
        }

        source.AdvanceUsn(200);
        var afterCreate = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterCreate.UsedUsn, Is.True);
            Assert.That(bulk.TotalSize, Is.EqualTo(expectedSize));
            Assert.That(bulk.TotalFileCount, Is.EqualTo(count));
        }

        var modifiedSize = 0L;

        for (var i = 0; i < count; i++)
        {
            var rec = 30 + i;
            var newSize = 200L + (i * 2);
            modifiedSize += newSize;
            source.SetRecord(
                rec,
                new MftUsnRecord
                {
                    Exists = true,
                    Sequence = 1,
                    PrimaryParent = 20,
                    PrimaryParentSequence = 1,
                    PrimaryName = $"renamed_{i:D4}.bin",
                    Size = newSize,
                    SizeKnown = true,
                    TotalNameCount = 1,
                });
            source.QueueEvent(MakeFrn(rec, 1), RenameNewNameReason | DataExtendReason | CloseReason);
        }

        source.AdvanceUsn(300);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bulk.TotalSize, Is.EqualTo(modifiedSize));
            Assert.That(bulk.TotalFileCount, Is.EqualTo(count));
        }

        for (var i = 0; i < count; i++)
        {
            var rec = 30 + i;
            source.RemoveRecord(rec);
            source.QueueEvent(MakeFrn(rec, 1), FileDeleteReason | CloseReason);
        }

        source.AdvanceUsn(400);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(bulk.TotalSize, Is.Zero);
            Assert.That(bulk.TotalFileCount, Is.Zero);
        }
    }

    [TestCase(21, 22)]
    [TestCase(22, 21)]
    public void TryRefresh_SameDeltaFilePathReplacementPreservesNewFile(int oldRec, int newRec)
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(oldRec, new MftRecordBuilder().FileName(20, 1, "target.bin").ResidentData(100))
            .Record(newRec, new MftRecordBuilder().FileName(20, 1, "staging.bin").ResidentData(500))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var work = cold.Root.SubDirectories.Single();

        source.RemoveRecord(oldRec);
        source.SetRecord(
            newRec,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "target.bin",
                Size = 750,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(oldRec, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(newRec, 1), RenameNewNameReason | DataExtendReason | CloseReason);
        source.AdvanceUsn(200);

        var warm = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(warm.UsedUsn, Is.True);
            Assert.That(work.TotalFileCount, Is.EqualTo(1));
            Assert.That(work.TotalSize, Is.EqualTo(750));
            Assert.That(work.Files.Single().Name, Is.EqualTo("target.bin"));
            Assert.That(work.Files.Single().Size, Is.EqualTo(750));
        }
    }

    [Test]
    public void TryRefresh_FetchIoErrorAbortsWithoutMutatingStoreOrAdvancingCursor()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Data"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "live.bin").ResidentData(256))
            .Build(64);

        var table = MftReader.Read(new MftMemoryVolume(image), 'T', 1, 4096, null, CancellationToken.None);
        var links = MftLinks.Build(table, CancellationToken.None);
        var reachable = new ulong[(table.Entries.Length + 63) >> 6];
        MftLinks.SetReachable(reachable, MftLayout.RootRecord);
        var capture = new MftUsnMaterializeCapture(table.Entries.Length);
        var root = MftScanner.Materialize(table, links, MftLayout.RootRecord, new DirectoryInfo(@"T:\"), new MftSubtreeTotals(), reachable, null, CancellationToken.None, capture);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var index = new MftUsnVolumeIndex(root.Store!, new MftUsnJournalInfo(100UL, 0, 100, 0, 1u), table, capture);

        source.SetFetchError(21, MftUsnErrorKind.IoError, 1117);
        source.QueueEvent(MakeFrn(21, 1), DataExtendReason | CloseReason);
        source.AdvanceUsn(200);

        var ok = index.TryRefresh(source, out var summary, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok, Is.False);
            Assert.That(summary.ErrorKind, Is.EqualTo(MftUsnErrorKind.IoError));
            Assert.That(summary.Win32Error, Is.EqualTo(1117));
            Assert.That(index.CursorUsn, Is.EqualTo(100));
            Assert.That(root.TotalFileCount, Is.EqualTo(1));
            Assert.That(root.TotalSize, Is.EqualTo(256));
        }

        var scanner = CreateScanner(source);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        source.SetFetchError(20, MftUsnErrorKind.IoError, 1117);
        source.QueueEvent(MakeFrn(20, 1), DataExtendReason | CloseReason);
        source.AdvanceUsn(300);
        var fallback = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(fallback.UsedUsn, Is.False);
        Assert.That(fallback.Root.TotalSize, Is.EqualTo(256));
    }

    [Test]
    public void TryRefresh_EarlyDeltaLimitAbortStopsReadDeltaWithDeltaLimitExceeded()
    {
        var image = BuildSimpleImage();
        var table = MftReader.Read(new MftMemoryVolume(image), 'T', 1, 4096, null, CancellationToken.None);
        var links = MftLinks.Build(table, CancellationToken.None);
        var reachable = new ulong[(table.Entries.Length + 63) >> 6];
        MftLinks.SetReachable(reachable, MftLayout.RootRecord);
        var capture = new MftUsnMaterializeCapture(table.Entries.Length);
        var root = MftScanner.Materialize(table, links, MftLayout.RootRecord, new DirectoryInfo(@"T:\"), new MftSubtreeTotals(), reachable, null, CancellationToken.None, capture);

        var directSource = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var index = new MftUsnVolumeIndex(root.Store!, new MftUsnJournalInfo(100UL, 0, 100, 0, 1u), table, capture, maxDeltaRecords: 2);

        for (var i = 0; i < 30; i++)
        {
            directSource.QueueEvent(MakeFrn(30 + i, 1), FileCreateReason | CloseReason);
        }

        directSource.AdvanceUsn(500);
        var ok = index.TryRefresh(directSource, out var summary, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ok, Is.False);
            Assert.That(summary.ErrorKind, Is.EqualTo(MftUsnErrorKind.DeltaLimitExceeded));
            Assert.That(index.CursorUsn, Is.EqualTo(100));
            Assert.That(directSource.PendingEventCount, Is.EqualTo(13));
        }

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source, maxDeltaRecords: 2);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        for (var i = 0; i < 30; i++)
        {
            source.QueueEvent(MakeFrn(30 + i, 1), FileCreateReason | CloseReason);
        }

        source.AdvanceUsn(500);
        var result = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.UsedUsn, Is.False);
            Assert.That(source.ReadDeltaErrors, Does.Contain(MftUsnErrorKind.DeltaLimitExceeded));
        }
    }

    [Test]
    public void TryRefresh_PreservesBaseReadModeOnUsnCacheHit()
    {
        var image = BuildSimpleImage();
        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, MftReadMode.Volume, null);
        Assert.That(cold.ReadMode, Is.EqualTo(MftReadMode.Volume));

        source.AdvanceUsn(200);
        var warm = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, MftReadMode.RawDisk, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(warm.UsedUsn, Is.True);
            Assert.That(warm.ReadMode, Is.EqualTo(MftReadMode.Volume));
        }
    }

    [Test]
    public void TryRefresh_TracksLiveExtraNamesAndExtraNameBytesAcrossHardlinkMutations()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Links"))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        Assert.That(cold.ExtraNames, Is.Zero);
        Assert.That(cold.ExtraNameBytes, Is.Zero);

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "a.bin",
                Alternates = [new MftUsnNameEntry(20, 1, "b.bin", 1), new MftUsnNameEntry(20, 1, "c.bin", 1)],
                Size = 1_000,
                SizeKnown = true,
                TotalNameCount = 3,
            });
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(200);

        var afterAdd = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterAdd.ExtraNames, Is.EqualTo(2));
            Assert.That(afterAdd.ExtraNameBytes, Is.EqualTo(2_000));
        }

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "a.bin",
                Alternates = [new MftUsnNameEntry(20, 1, "b.bin", 1)],
                Size = 2_500,
                SizeKnown = true,
                TotalNameCount = 2,
            });
        source.QueueEvent(MakeFrn(30, 1), HardlinkChangeReason | DataExtendReason | CloseReason);
        source.AdvanceUsn(300);

        var afterResizeAndUnlink = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterResizeAndUnlink.ExtraNames, Is.EqualTo(1));
            Assert.That(afterResizeAndUnlink.ExtraNameBytes, Is.EqualTo(2_500));
        }

        source.RemoveRecord(30);
        source.QueueEvent(MakeFrn(30, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(400);

        var afterDelete = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterDelete.ExtraNames, Is.Zero);
            Assert.That(afterDelete.ExtraNameBytes, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_RecyclesDetachedDirectorySlotsWhenNoLiveFacadeExists()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Anchor"))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var store = cold.Root.Store!;
        Assert.That(store.DirectoryCount, Is.EqualTo(2));

        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "TempDir",
            });
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(200);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(store.DirectoryCount, Is.EqualTo(3));

        source.RemoveRecord(30);
        source.QueueEvent(MakeFrn(30, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "ReusedDir",
            });
        source.QueueEvent(MakeFrn(31, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(400);
        var afterReuse = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(store.DirectoryCount, Is.EqualTo(3));
            Assert.That(afterReuse.Root.TotalDirectoryCount, Is.EqualTo(2));
            Assert.That(afterReuse.Root.SubDirectories.Select(static x => x.Name), Is.EquivalentTo(new[] { "Anchor", "ReusedDir" }));
        }
    }

    [Test]
    public void TryRefresh_SubfolderScanFromUsnCache_RehomesAlternativeHardlinksInsideSubfolder()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(21, 1, "Nested"))
            .Record(
                30,
                new MftRecordBuilder()
                    .FileName(20, 1, "primary.bin")
                    .FileName(22, 1, "rehomed.bin")
                    .NonResidentData(4096))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(cold.UsedUsn, Is.False);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        var subCached = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(subCached.UsedUsn, Is.True);
            Assert.That(subCached.Root.AbsolutePath, Is.EqualTo(@"T:\Sub"));
            Assert.That(subCached.Root.TotalSize, Is.EqualTo(4096));
            Assert.That(subCached.Root.TotalFileCount, Is.EqualTo(1));
            Assert.That(subCached.Root.TotalDirectoryCount, Is.EqualTo(1));
            Assert.That(subCached.Root.SubDirectories.Single().Files.Single().Name, Is.EqualTo("rehomed.bin"));
            Assert.That(subCached.ExtraNames, Is.EqualTo(1));
            Assert.That(subCached.ExtraNameBytes, Is.EqualTo(4096));
            Assert.That(cold.Root.SubDirectories.Single(static x => x.Name == "Other").Files.Single().Name, Is.EqualTo("primary.bin"));
        }

        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "other2.bin",
                Alternates = [new MftUsnNameEntry(21, 1, "sub2.bin", 1)],
                Size = 1024,
                SizeKnown = true,
                TotalNameCount = 2,
            });
        source.QueueEvent(MakeFrn(31, 1), FileCreateReason | HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(200);

        var subAfterAdd = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(subAfterAdd.UsedUsn, Is.True);
            Assert.That(subAfterAdd.Root.TotalSize, Is.EqualTo(5120));
            Assert.That(subAfterAdd.Root.TotalFileCount, Is.EqualTo(2));
            Assert.That(subAfterAdd.Root.Files.Single().Name, Is.EqualTo("sub2.bin"));
            Assert.That(subAfterAdd.ExtraNames, Is.EqualTo(2));
            Assert.That(subAfterAdd.ExtraNameBytes, Is.EqualTo(5120));
        }

        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "other2.bin",
                Size = 1024,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(31, 1), HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(300);

        var subAfterUnlink = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(subAfterUnlink.UsedUsn, Is.True);
            Assert.That(subAfterUnlink.Root.TotalSize, Is.EqualTo(4096));
            Assert.That(subAfterUnlink.Root.TotalFileCount, Is.EqualTo(1));
            Assert.That(subAfterUnlink.Root.Files, Is.Empty);
            Assert.That(subAfterUnlink.ExtraNames, Is.EqualTo(1));
            Assert.That(subAfterUnlink.ExtraNameBytes, Is.EqualTo(4096));
        }
    }

    [TestCase("damaged")]
    [TestCase("partial")]
    [TestCase("nameless")]
    [TestCase("detached")]
    [TestCase("unknownSize")]
    public void TryRefresh_IncompleteMftScan_IsNotCachedInUsnCache(string mode)
    {
        var builder = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().FileName(MftLayout.RootRecord, 1, "good.bin").ResidentData(100));

        switch (mode)
        {
            case "damaged":
                builder.Record(21, new MftRecordBuilder().WithoutSignature().FileName(MftLayout.RootRecord, 1, "bad.bin"));
                break;
            case "partial":
                builder.Record(21, new MftRecordBuilder().FileName(MftLayout.RootRecord, 1, "part.bin").BrokenAttribute());
                break;
            case "nameless":
                builder.Record(21, new MftRecordBuilder().ResidentData(50));
                break;
            case "detached":
                builder.Record(21, new MftRecordBuilder().FileName(45, 1, "orphan.bin").ResidentData(50));
                break;
            case "unknownSize":
                builder.Record(21, new MftRecordBuilder().FileName(MftLayout.RootRecord, 1, "nosize.bin"));
                break;
        }

        var image = builder.Build(64);
        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var first = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var second = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(first.IsComplete, Is.False);
            Assert.That(first.UsedUsn, Is.False);
            Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.False);
            Assert.That(second.UsedUsn, Is.False);
            Assert.That(second.IsComplete, Is.False);
        }
    }

    [Test]
    public void TryRefresh_NonV2DeltaAndIncompleteDeltaRecords_RejectWithoutMutatingTreeOrCursor()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Data"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "keep.bin").NonResidentData(8192))
            .Build(64);

        var table = MftReader.Read(new MftMemoryVolume(image), 'T', 1, 4096, null, CancellationToken.None);
        var links = MftLinks.Build(table, CancellationToken.None);
        var reachable = new ulong[(table.Entries.Length + 63) >> 6];
        MftLinks.SetReachable(reachable, MftLayout.RootRecord);
        var capture = new MftUsnMaterializeCapture(table.Entries.Length);
        var root = MftScanner.Materialize(table, links, MftLayout.RootRecord, new DirectoryInfo(@"T:\"), new MftSubtreeTotals(), reachable, null, CancellationToken.None, capture);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var index = new MftUsnVolumeIndex(root.Store!, new MftUsnJournalInfo(100UL, 0, 100, 0, 1u), table, capture);

        source.ReadError = (MftUsnErrorKind.NotSupported, 0);
        source.AdvanceUsn(200);
        var nonV2Ok = index.TryRefresh(source, out var nonV2Summary, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(nonV2Ok, Is.False);
            Assert.That(nonV2Summary.ErrorKind, Is.EqualTo(MftUsnErrorKind.NotSupported));
            Assert.That(index.CursorUsn, Is.EqualTo(100));
            Assert.That(root.TotalSize, Is.EqualTo(8192));
            Assert.That(root.TotalFileCount, Is.EqualTo(1));
        }

        var nonResidentAttrListRaw = new MftRecordBuilder()
            .WithSequence(1)
            .AttributeListRuns(64, [0x11, 0x01, 0x05, 0x00])
            .FileName(20, 1, "keep.bin")
            .Build();
        MftLayout.ApplyFixup(nonResidentAttrListRaw, 512);
        var wrapped = new byte[12 + nonResidentAttrListRaw.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(wrapped, MakeFrn(21, 1));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wrapped.AsSpan(8), nonResidentAttrListRaw.Length);
        nonResidentAttrListRaw.CopyTo(wrapped.AsSpan(12));
        var parsedNonResident = MftUsnNativeSource.ParseFileRecordBuffer(wrapped, 21);

        source.SetRecord(21, parsedNonResident);
        source.QueueEvent(MakeFrn(21, 1), HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(300);

        var incompleteOk = index.TryRefresh(source, out var incompleteSummary, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(incompleteOk, Is.False);
            Assert.That(incompleteSummary.ErrorKind, Is.EqualTo(MftUsnErrorKind.IoError));
            Assert.That(index.CursorUsn, Is.EqualTo(100));
            Assert.That(root.TotalSize, Is.EqualTo(8192));
            Assert.That(root.TotalFileCount, Is.EqualTo(1));
            Assert.That(root.SubDirectories.Single().Files.Single().Name, Is.EqualTo("keep.bin"));
        }

        var scanner = CreateScanner(source);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        source.SetRecord(21, parsedNonResident);
        source.QueueEvent(MakeFrn(21, 1), HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(400);

        var fallback = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fallback.UsedUsn, Is.False);
            Assert.That(fallback.Root.TotalSize, Is.EqualTo(8192));
            Assert.That(fallback.Root.TotalFileCount, Is.EqualTo(1));
        }

        var namelessRaw = new MftRecordBuilder()
            .WithSequence(1)
            .NonResidentData(8192)
            .Build();
        MftLayout.ApplyFixup(namelessRaw, 512);
        var namelessWrapped = new byte[12 + namelessRaw.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(namelessWrapped, MakeFrn(21, 1));
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(namelessWrapped.AsSpan(8), namelessRaw.Length);
        namelessRaw.CopyTo(namelessWrapped.AsSpan(12));
        var parsedNameless = MftUsnNativeSource.ParseFileRecordBuffer(namelessWrapped, 21);

        source.SetRecord(21, parsedNameless);
        source.QueueEvent(MakeFrn(21, 1), HardlinkChangeReason | CloseReason);
        source.AdvanceUsn(500);

        var namelessOk = index.TryRefresh(source, out var namelessSummary, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(namelessOk, Is.False);
            Assert.That(namelessSummary.ErrorKind, Is.EqualTo(MftUsnErrorKind.IoError));
            Assert.That(index.CursorUsn, Is.EqualTo(100));
            Assert.That(root.TotalSize, Is.EqualTo(8192));
            Assert.That(root.TotalFileCount, Is.EqualTo(1));
            Assert.That(root.SubDirectories.Single().Files.Single().Name, Is.EqualTo("keep.bin"));
        }
    }

    [Test]
    public async Task TryRefresh_SubfolderScanFromUsnCache_CancelBeforeSubtreeRehomeThrowsAndKeepsIndexUsable()
    {
        var builder = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(21, 1, "Nested"))
            .Record(
                30,
                new MftRecordBuilder()
                    .FileName(20, 1, "primary.bin")
                    .FileName(22, 1, "rehomed.bin")
                    .NonResidentData(4096));

        const int extraFiles = 1200;
        long expectedExistingBytes = 4096;

        for (var i = 0; i < extraFiles; i++)
        {
            var size = 100 + (i % 7);
            expectedExistingBytes += size;
            builder.Record(
                40 + i,
                new MftRecordBuilder()
                    .FileName(22, 1, $"f_{i:D4}.bin")
                    .ResidentData(size));
        }

        var image = builder.Build(40 + extraFiles + 16);
        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(cold.UsedUsn, Is.False);
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        source.SetRecord(
            40 + extraFiles + 1,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 21,
                PrimaryParentSequence = 1,
                PrimaryName = "delta.bin",
                Size = 2048,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(40 + extraFiles + 1, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(200);

        using var cts = new CancellationTokenSource();
        source.OnDispose = () =>
        {
            source.OnDispose = null;
            cts.Cancel();
        };

        Assert.Throws<OperationCanceledException>(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, cts.Token));
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);

        var afterCancel = await Task.Run(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterCancel.UsedUsn, Is.True);
            Assert.That(afterCancel.Root.AbsolutePath, Is.EqualTo(@"T:\Sub"));
            Assert.That(afterCancel.Root.TotalSize, Is.EqualTo(expectedExistingBytes + 2048));
            Assert.That(afterCancel.Root.TotalFileCount, Is.EqualTo(extraFiles + 2));
            Assert.That(afterCancel.Root.TotalDirectoryCount, Is.EqualTo(1));
            Assert.That(afterCancel.ExtraNames, Is.EqualTo(1));
            Assert.That(afterCancel.ExtraNameBytes, Is.EqualTo(4096));
            Assert.That(afterCancel.Root.Files.Single().Name, Is.EqualTo("delta.bin"));
            Assert.That(afterCancel.Root.SubDirectories.Single().Files.Any(static x => x.Name == "rehomed.bin"), Is.True);
        }
    }

    [Test]
    public async Task ResolveSubtreeRoot_CancelledDuringRehomeMaterialize_ReleasesLocksWithoutCloningSubtree()
    {
        var builder = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(21, 1, "Nested"))
            .Record(
                30,
                new MftRecordBuilder()
                    .FileName(20, 1, "primary.bin")
                    .FileName(22, 1, "rehomed.bin")
                    .NonResidentData(4096));

        const int fileCount = 1100;

        for (var i = 0; i < fileCount; i++)
        {
            builder.Record(
                31 + i,
                new MftRecordBuilder()
                    .FileName(22, 1, $"item_{i:D4}.bin")
                    .ResidentData(64));
        }

        var image = builder.Build(31 + fileCount + 8);
        var table = MftReader.Read(new MftMemoryVolume(image), 'T', 1, 4096, null, CancellationToken.None);
        var links = MftLinks.Build(table, CancellationToken.None);
        var reachable = new ulong[(table.Entries.Length + 63) >> 6];
        MftLinks.SetReachable(reachable, MftLayout.RootRecord);
        var capture = new MftUsnMaterializeCapture(table.Entries.Length);
        var root = MftScanner.Materialize(table, links, MftLayout.RootRecord, new DirectoryInfo(@"T:\"), new MftSubtreeTotals(), reachable, null, CancellationToken.None, capture);

        var index = new MftUsnVolumeIndex(root.Store!, new MftUsnJournalInfo(100UL, 0, 100, 0, 1u), table, capture);
        var subDirInfo = new DirectoryInfo(@"T:\Sub");
        Assert.That(index.TryResolveDirectory(subDirInfo, out var subDirIndex), Is.True);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        Assert.Throws<OperationCanceledException>(
            () => index.ResolveSubtreeRoot(subDirIndex, subDirInfo, out _, out _, cancelled.Token));

        var subStore = new ScanTreeStore(16, singleWriter: true);
        var dirMap = new Dictionary<int, int>();
        var queue = new Queue<(int SrcDirIdx, int DstParentIdx, int OverrideNameId)>();
        queue.Enqueue((subDirIndex, -1, subStore.Names.Intern("Sub")));

        Assert.Throws<OperationCanceledException>(
            () => index.CloneQueuedDirectoriesLocked(subStore, LocalNameCache.Create(), dirMap, queue, cancelled.Token));

        var lockAcquiredOffThread = await Task.Run(
            () =>
            {
                if (!index.Store.FacadeLock.TryEnter())
                {
                    return false;
                }

                index.Store.FacadeLock.Exit();
                return true;
            });

        var materialized = index.ResolveSubtreeRoot(subDirIndex, subDirInfo, out var extraNames, out var extraNameBytes, CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(subStore.DirectoryCount, Is.Zero);
            Assert.That(dirMap, Is.Empty);
            Assert.That(lockAcquiredOffThread, Is.True);
            Assert.That(materialized.TotalSize, Is.EqualTo(4096 + fileCount * 64L));
            Assert.That(materialized.TotalFileCount, Is.EqualTo(1 + fileCount));
            Assert.That(materialized.TotalDirectoryCount, Is.EqualTo(1));
            Assert.That(extraNames, Is.EqualTo(1));
            Assert.That(extraNameBytes, Is.EqualTo(4096));
        }
    }

    [Test]
    public void TryRefresh_CancelBeforeResolveSubtree_PreservesUsnLostMarksForNextScan()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "keep.bin").ResidentData(50))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single().Files.Single(static x => x.Name == "marked.bin").Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        using var cts = new CancellationTokenSource();
        source.OnDispose = () =>
        {
            source.OnDispose = null;
            cts.Cancel();
        };

        Assert.Throws<OperationCanceledException>(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, cts.Token));
        Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.True);
        Assert.That(cold.Root.SubDirectories.Single().Files.Select(static x => x.Name), Is.EqualTo(new[] { "keep.bin" }));

        var retry = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var third = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(retry.UsedUsn, Is.True);
            Assert.That(retry.UsnLostMarks, Is.EqualTo(1));
            Assert.That(third.UsedUsn, Is.True);
            Assert.That(third.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_ConsecutiveCancelledRefreshes_AccumulateUsnLostMarksUntilDelivered()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "a.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "b.bin").ResidentData(200))
            .Record(23, new MftRecordBuilder().FileName(20, 1, "c.bin").ResidentData(300))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        foreach (var file in cold.Root.SubDirectories.Single().Files)
        {
            file.Delete();
        }

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        using (var cts1 = new CancellationTokenSource())
        {
            source.OnDispose = () =>
            {
                source.OnDispose = null;
                cts1.Cancel();
            };

            Assert.Throws<OperationCanceledException>(
                () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, cts1.Token));
        }

        source.RemoveRecord(22);
        source.RemoveRecord(23);
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(23, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        using (var cts2 = new CancellationTokenSource())
        {
            source.OnDispose = () =>
            {
                source.OnDispose = null;
                cts2.Cancel();
            };

            Assert.Throws<OperationCanceledException>(
                () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, cts2.Token));
        }

        var delivered = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var afterDelivery = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(delivered.UsedUsn, Is.True);
            Assert.That(delivered.UsnLostMarks, Is.EqualTo(3));
            Assert.That(afterDelivery.UsedUsn, Is.True);
            Assert.That(afterDelivery.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_CancelDuringProgressReporting_PreservesUsnLostMarksForNextScan()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single().Files.Single().Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        using var cts = new CancellationTokenSource();
        var progress = new ScanProgress();
        progress.OnVolumeReady(() => cts.Cancel());

        Assert.Throws<OperationCanceledException>(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, progress, cts.Token));

        var retry = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(retry.UsedUsn, Is.True);
            Assert.That(retry.UsnLostMarks, Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_CancelDuringDeltaRead_LeavesMarkedEntryAndCursorIntact()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var marked = cold.Root.SubDirectories.Single().Files.Single();
        marked.Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        using var cts = new CancellationTokenSource();
        source.OnReadDelta = () =>
        {
            source.OnReadDelta = null;
            cts.Cancel();
        };

        Assert.Throws<OperationCanceledException>(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, cts.Token));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cold.Root.SubDirectories.Single().Files.Single().IsDeleted, Is.True);
            Assert.That(source.PendingEventCount, Is.EqualTo(1));
        }

        var retry = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(retry.UsedUsn, Is.True);
            Assert.That(retry.UsnLostMarks, Is.EqualTo(1));
            Assert.That(source.ReadDeltaCalls, Is.EqualTo(new[] { (100UL, 100L), (100UL, 100L) }));
        }
    }

    [Test]
    public void TryRefresh_UnrelatedSubtreeScanAfterCancel_DoesNotConsumeParentUsnLostMarks()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(23, new MftRecordBuilder().FileName(22, 1, "other.bin").ResidentData(50))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single(static x => x.Name == "Work").Files.Single().Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        using var cts = new CancellationTokenSource();
        source.OnDispose = () =>
        {
            source.OnDispose = null;
            cts.Cancel();
        };

        Assert.Throws<OperationCanceledException>(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, cts.Token));

        var unrelated = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Other"), 'T', 2, 4096, null);
        var retry = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var third = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(unrelated.UsedUsn, Is.True);
            Assert.That(unrelated.UsnLostMarks, Is.Zero);
            Assert.That(retry.UsedUsn, Is.True);
            Assert.That(retry.UsnLostMarks, Is.EqualTo(1));
            Assert.That(third.UsedUsn, Is.True);
            Assert.That(third.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_ChildSubtreeFirstScan_DoesNotConsumeParentUsnLostMarks_AndTracksFutureMarks()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "a.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "b.bin").ResidentData(200))
            .Record(23, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(24, new MftRecordBuilder().FileName(23, 1, "other.bin").ResidentData(50))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var workFiles = cold.Root.SubDirectories.Single(static x => x.Name == "Work").Files;
        workFiles.Single(static x => x.Name == "a.bin").Delete();
        workFiles.Single(static x => x.Name == "b.bin").Delete();

        // First scan of Work must not swallow parent T:\'s lost mark for a.bin.
        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var workFirst = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Work"), 'T', 2, 4096, null);
        var otherFirst = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Other"), 'T', 2, 4096, null);
        var rootFirstRetry = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(workFirst.UsnLostMarks, Is.Zero);
            Assert.That(otherFirst.UsnLostMarks, Is.Zero);
            Assert.That(rootFirstRetry.UsnLostMarks, Is.EqualTo(1));
        }

        // Now Work and Other are both tracked roots; deleting b.bin credits Work and T:\, not Other.
        source.RemoveRecord(22);
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        var otherSecond = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Other"), 'T', 2, 4096, null);
        var workSecond = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Work"), 'T', 2, 4096, null);
        var rootSecond = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(otherSecond.UsnLostMarks, Is.Zero);
            Assert.That(workSecond.UsnLostMarks, Is.EqualTo(1));
            Assert.That(rootSecond.UsnLostMarks, Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_DeletedMarkedSubdirectory_CreditsParentOnlyAndNotSibling()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(23, new MftRecordBuilder().FileName(22, 1, "other.bin").ResidentData(50))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Work"), 'T', 2, 4096, null);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Other"), 'T', 2, 4096, null);

        cold.Root.SubDirectories.Single(static x => x.Name == "Work").Delete();

        source.RemoveRecord(21);
        source.RemoveRecord(20);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(20, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var sibling = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Other"), 'T', 2, 4096, null);
        var parent = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sibling.UsnLostMarks, Is.Zero);
            Assert.That(parent.UsnLostMarks, Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_UnpublishedSameRootScan_DoesNotConsumeUsnLostMarksUntilAcknowledged()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single(static x => x.Name == "Work").Files.Single().Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        using var cts = new CancellationTokenSource();
        source.OnDispose = () =>
        {
            source.OnDispose = null;
            cts.Cancel();
        };

        Assert.Throws<OperationCanceledException>(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, cts.Token, MftUsnLostMarksMode.Peek));

        // Background scan without UI publication (e.g. scan_directory show=false) must neither report nor consume.
        var background = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        // Peek without acknowledgment (e.g. cancelled or rejected before ApplyScanResult) preserves pending count.
        var unpublished = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        var published = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(background.UsedUsn, Is.True);
            Assert.That(background.UsnLostMarks, Is.Zero);
            Assert.That(unpublished.UsnLostMarks, Is.EqualTo(1));
            Assert.That(published.UsnLostMarks, Is.EqualTo(1));
        }

        MftScanner.AcknowledgeUsnResult(published);

        var afterAck = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        Assert.That(afterAck.UsnLostMarks, Is.Zero);
    }

    [Test]
    public void TryRefresh_ConcurrentLostMarkBetweenPeekAndAcknowledge_PreservesRemainingCount()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "first.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "second.bin").ResidentData(200))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        foreach (var file in cold.Root.SubDirectories.Single(static x => x.Name == "Work").Files)
        {
            file.Delete();
        }

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var firstPeek = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        var secondPeek = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        // Before either peek is acknowledged, a background scan discovers a second deleted marked file.
        source.RemoveRecord(22);
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        var background = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        MftScanner.AcknowledgeUsnResult(firstPeek);
        var afterFirstAck = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        // Acknowledging the second overlapping peek with the same watermark must be idempotent and not consume the second loss.
        MftScanner.AcknowledgeUsnResult(secondPeek);
        var afterSecondAck = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        MftScanner.AcknowledgeUsnResult(afterSecondAck);
        var afterFinalAck = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstPeek.UsnLostMarks, Is.EqualTo(1));
            Assert.That(secondPeek.UsnLostMarks, Is.EqualTo(1));
            Assert.That(background.UsnLostMarks, Is.Zero);
            Assert.That(afterFirstAck.UsnLostMarks, Is.EqualTo(1));
            Assert.That(afterSecondAck.UsnLostMarks, Is.EqualTo(1));
            Assert.That(afterFinalAck.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public async Task TryRefresh_AcknowledgeDoesNotWaitForBackgroundUsnJournalRead()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single(static x => x.Name == "Work").Files.Single().Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var peeked = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        Assert.That(peeked.UsnLostMarks, Is.EqualTo(1));

        using var enteredDelta = new ManualResetEventSlim(false);
        using var releaseDelta = new ManualResetEventSlim(false);
        source.OnReadDelta = () =>
        {
            source.OnReadDelta = null;
            enteredDelta.Set();
            releaseDelta.Wait(TimeSpan.FromSeconds(5));
        };

        var backgroundTask = Task.Run(
            () => scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None));

        Assert.That(enteredDelta.Wait(TimeSpan.FromSeconds(5)), Is.True);

        var ackTask = Task.Run(() => MftScanner.AcknowledgeUsnResult(peeked));
        var ackCompletedWhileReading = true;

        try
        {
            await ackTask.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch (TimeoutException)
        {
            ackCompletedWhileReading = false;
        }

        releaseDelta.Set();
        await backgroundTask;
        await ackTask;

        var afterAck = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ackCompletedWhileReading, Is.True);
            Assert.That(afterAck.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_StaleReceiptFromDeletedDirectory_DoesNotAcknowledgeNewDirectoryReusingSlot()
    {
        // Hardlink record 25 lives in Other (22) and also links into OldDir (20), so scanning OldDir
        // clones the subtree instead of keeping a live facade on Store's slot for OldDir.
        // That lets TryRecycleDirectorySlotLocked reuse OldDir's exact slot immediately for NewDir.
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "OldDir"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "old-marked.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(
                25,
                new MftRecordBuilder()
                    .FileName(22, 1, "shared-primary.bin")
                    .FileName(20, 1, "shared-link.bin")
                    .ResidentData(64))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var store = cold.Root.Store!;
        var oldSlot = FindChildDirIndex(store, 0, "OldDir");
        Assert.That(oldSlot, Is.GreaterThan(0));

        // First scan registers OldDir as a tracked root (clone keeps Store's OldDir slot without a facade).
        var oldInitial = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\OldDir"), 'T', 2, 4096, null);
        Assert.That(oldInitial.Root.Store, Is.Not.SameAs(store));
        MarkFileDeletedInStore(store, oldSlot, "old-marked.bin");

        // Delete old-marked.bin and take a Peek result for OldDir without acknowledging it.
        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var staleOldResult = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\OldDir"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        Assert.That(staleOldResult.UsnLostMarks, Is.EqualTo(1));

        // Remove the hardlink in OldDir and delete OldDir so its slot is recycled.
        source.SetRecord(
            25,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 22,
                PrimaryParentSequence = 1,
                PrimaryName = "shared-primary.bin",
                Size = 64,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.RemoveRecord(20);
        source.QueueEvent(MakeFrn(25, 1), CloseReason);
        source.QueueEvent(MakeFrn(20, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        // Create NewDir (reuses OldDir's slot) with a file, scan NewDir to register it, mark and delete the file.
        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "NewDir",
            });
        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 30,
                PrimaryParentSequence = 1,
                PrimaryName = "new-marked.bin",
                Size = 120,
                SizeKnown = true,
            });
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | CloseReason);
        source.QueueEvent(MakeFrn(31, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(400);

        var newDirInitial = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\NewDir"), 'T', 2, 4096, null);
        Assert.That(newDirInitial.Root.DirIndex, Is.EqualTo(oldSlot));
        newDirInitial.Root.Files.Single(static x => x.Name == "new-marked.bin").Delete();

        source.RemoveRecord(31);
        source.QueueEvent(MakeFrn(31, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(500);

        var newBeforeStaleAck = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\NewDir"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        // Late acknowledgment of the stale OldDir receipt must not wipe NewDir's pending loss.
        MftScanner.AcknowledgeUsnResult(staleOldResult);

        var newAfterStaleAck = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\NewDir"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        MftScanner.AcknowledgeUsnResult(newAfterStaleAck);

        var newAfterOwnAck = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\NewDir"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(newBeforeStaleAck.UsnLostMarks, Is.EqualTo(1));
            Assert.That(newAfterStaleAck.UsnLostMarks, Is.EqualTo(1));
            Assert.That(newAfterOwnAck.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_StaleFirstPeekReceiptFromDeletedDirectory_DoesNotRegisterReusedSlotForTracking()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "OldDir"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(
                25,
                new MftRecordBuilder()
                    .FileName(22, 1, "shared-primary.bin")
                    .FileName(20, 1, "shared-link.bin")
                    .ResidentData(64))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var store = cold.Root.Store!;
        var oldSlot = FindChildDirIndex(store, 0, "OldDir");
        Assert.That(oldSlot, Is.GreaterThan(0));

        // First-time Peek on OldDir (watermark = 0, not acknowledged yet; clone avoids creating a facade on Store).
        var staleFirstPeek = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\OldDir"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        Assert.That(staleFirstPeek.Root.Store, Is.Not.SameAs(store));

        // Delete OldDir so its slot is recycled.
        source.SetRecord(
            25,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 22,
                PrimaryParentSequence = 1,
                PrimaryName = "shared-primary.bin",
                Size = 64,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.RemoveRecord(20);
        source.QueueEvent(MakeFrn(25, 1), CloseReason);
        source.QueueEvent(MakeFrn(20, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        // Allocate NewDir on the recycled slot, but do not scan NewDir yet.
        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "NewDir",
            });
        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 30,
                PrimaryParentSequence = 1,
                PrimaryName = "root-marked.bin",
                Size = 80,
                SizeKnown = true,
            });
        source.QueueEvent(MakeFrn(30, 1), FileCreateReason | CloseReason);
        source.QueueEvent(MakeFrn(31, 1), FileCreateReason | CloseReason);
        source.AdvanceUsn(300);

        var rootView = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var newDirInRoot = rootView.Root.SubDirectories.Single(static x => x.Name == "NewDir");
        Assert.That(newDirInRoot.DirIndex, Is.EqualTo(oldSlot));
        newDirInRoot.Files.Single(static x => x.Name == "root-marked.bin").Delete();

        // Acknowledging OldDir's stale first-time Peek must NOT start tracking NewDir.
        MftScanner.AcknowledgeUsnResult(staleFirstPeek);

        source.RemoveRecord(31);
        source.QueueEvent(MakeFrn(31, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(400);

        var newDirFirstScan = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\NewDir"), 'T', 2, 4096, null);
        var rootAfterDelete = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(newDirFirstScan.UsnLostMarks, Is.Zero);
            Assert.That(rootAfterDelete.UsnLostMarks, Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_RenamedDirectoryKeepsSlotGeneration_ReceiptStillAcknowledges()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "marked.bin").ResidentData(100))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Work"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single(static x => x.Name == "Work").Files.Single().Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var peekBeforeRename = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Work"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        Assert.That(peekBeforeRename.UsnLostMarks, Is.EqualTo(1));

        // Rename Work -> RenamedWork (same FRN and sequence, same slot generation).
        source.SetRecord(
            20,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "RenamedWork",
            });
        source.QueueEvent(MakeFrn(20, 1), CloseReason);
        source.AdvanceUsn(300);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        MftScanner.AcknowledgeUsnResult(peekBeforeRename);

        var afterAck = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\RenamedWork"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        Assert.That(afterAck.UsnLostMarks, Is.Zero);
    }

    [Test]
    public void TryRefresh_ReattachedSubdirectoryAcrossTwoDeltas_RestoresLostMarkTrackingForSubtree()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Parent"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(20, 1, "Child"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(21, 1, "GrandChild"))
            .Record(23, new MftRecordBuilder().FileName(21, 1, "child.bin").ResidentData(100))
            .Record(24, new MftRecordBuilder().FileName(22, 1, "grand.bin").ResidentData(200))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        Assert.That(cold.Root.TotalFileCount, Is.EqualTo(2));
        var initialChild = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Parent\Child"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        var childSlotBeforeMove = initialChild.Root.DirIndex;
        Assert.That(MftScanner.AcknowledgeUsnResult(initialChild), Is.Zero);

        // Delta 1: Parent disappears before Child's move event arrives, invalidating Child and GrandChild slots.
        source.RemoveRecord(20);
        source.QueueEvent(MakeFrn(20, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        // Delta 2: Child is reattached directly under volume root reusing the same directory slot.
        source.SetRecord(
            21,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = MftLayout.RootRecord,
                PrimaryParentSequence = 1,
                PrimaryName = "Child",
            });
        source.QueueEvent(MakeFrn(21, 1), CloseReason);
        source.AdvanceUsn(300);

        var reattachedChild = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Child"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        Assert.That(reattachedChild.Root.DirIndex, Is.EqualTo(childSlotBeforeMove));
        _ = MftScanner.AcknowledgeUsnResult(reattachedChild);

        var reattachedGrandChild = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Child\GrandChild"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        _ = MftScanner.AcknowledgeUsnResult(reattachedGrandChild);

        reattachedChild.Root.Files.Single(static x => x.Name == "child.bin").Delete();
        reattachedGrandChild.Root.Files.Single(static x => x.Name == "grand.bin").Delete();

        // Delta 3: delete both marked files; Child, GrandChild and volume root must all report losses.
        source.RemoveRecord(23);
        source.RemoveRecord(24);
        source.QueueEvent(MakeFrn(23, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(24, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(400);

        var childAfterDelete = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Child"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        var grandAfterDelete = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Child\GrandChild"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        var volumeAfterDelete = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        // Stale receipt from before detach must not acknowledge losses on the reattached slot.
        var staleAck = MftScanner.AcknowledgeUsnResult(initialChild);
        var childAck = MftScanner.AcknowledgeUsnResult(childAfterDelete);
        var grandAck = MftScanner.AcknowledgeUsnResult(grandAfterDelete);
        var volumeAck = MftScanner.AcknowledgeUsnResult(volumeAfterDelete);

        var childAfterAck = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\Child"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(childAfterDelete.UsnLostMarks, Is.EqualTo(2));
            Assert.That(grandAfterDelete.UsnLostMarks, Is.EqualTo(1));
            Assert.That(volumeAfterDelete.UsnLostMarks, Is.EqualTo(2));
            Assert.That(staleAck, Is.Zero);
            Assert.That(childAck, Is.EqualTo(2));
            Assert.That(grandAck, Is.EqualTo(1));
            Assert.That(volumeAck, Is.EqualTo(2));
            Assert.That(childAfterAck.UsnLostMarks, Is.Zero);
        }
    }

    [Test]
    public void TryRefresh_DeepDirectoryAtDepth512_SurvivesSiblingRemovalAndReportsLostMarks()
    {
        const int depth = 512;
        const int firstDirRec = 20;
        const int siblingRec = firstDirRec + depth;
        const int fileRec = siblingRec + 1;

        var builder = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(siblingRec, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sibling"));

        var parentRec = MftLayout.RootRecord;
        var segments = new string[depth];

        for (var i = 0; i < depth; i++)
        {
            var rec = firstDirRec + i;
            var name = $"d{i:D3}";
            segments[i] = name;
            builder.Record(rec, new MftRecordBuilder().AsDirectory().FileName(parentRec, 1, name));
            parentRec = rec;
        }

        builder.Record(fileRec, new MftRecordBuilder().FileName(parentRec, 1, "deep.bin").ResidentData(64));
        var image = builder.Build(fileRec + 16);

        var deepPath = @"T:\" + string.Join('\\', segments);
        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var deepInitial = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(deepPath), 'T', 2, 4096, null);
        deepInitial.Root.Files.Single(static x => x.Name == "deep.bin").Delete();

        // Removing an unrelated sibling triggers reachability cleanup in InvalidateDetachedSubtreesLocked.
        source.RemoveRecord(siblingRec);
        source.QueueEvent(MakeFrn(siblingRec, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        // Deleting the marked file at depth 512 must report on both the deep root and the volume root.
        source.RemoveRecord(fileRec);
        source.QueueEvent(MakeFrn(fileRec, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        var deepAfterDelete = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(deepPath),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);
        var volumeAfterDelete = scanner.Calculate(
            new MftMemoryVolume(image),
            new DirectoryInfo(@"T:\"),
            'T',
            2,
            4096,
            null,
            CancellationToken.None,
            MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(deepAfterDelete.UsedUsn, Is.True);
            Assert.That(deepAfterDelete.UsnLostMarks, Is.EqualTo(1));
            Assert.That(volumeAfterDelete.UsnLostMarks, Is.EqualTo(1));
            Assert.That(MftScanner.AcknowledgeUsnResult(deepAfterDelete), Is.EqualTo(1));
            Assert.That(MftScanner.AcknowledgeUsnResult(volumeAfterDelete), Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_OverlappingPeekReceipts_AcknowledgeReturnsOnlyNewlyAcknowledgedDelta()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Work"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "first.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "second.bin").ResidentData(200))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var work = cold.Root.SubDirectories.Single(static x => x.Name == "Work");

        foreach (var file in work.Files)
        {
            file.Delete();
        }

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var firstPeek = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        var duplicatePeek = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        source.RemoveRecord(22);
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(300);

        var newerPeek = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        var firstDelta = MftScanner.AcknowledgeUsnResult(firstPeek);
        var duplicateDelta = MftScanner.AcknowledgeUsnResult(duplicatePeek);
        var newerDelta = MftScanner.AcknowledgeUsnResult(newerPeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstPeek.UsnLostMarks, Is.EqualTo(1));
            Assert.That(duplicatePeek.UsnLostMarks, Is.EqualTo(1));
            Assert.That(newerPeek.UsnLostMarks, Is.EqualTo(2));
            Assert.That(firstDelta, Is.EqualTo(1));
            Assert.That(duplicateDelta, Is.Zero);
            Assert.That(newerDelta, Is.EqualTo(1));
        }
    }

    [Test]
    public void TryRefresh_EvictedUsnCacheBeforeAcknowledge_DeliversLostMarksOnceAndAllowsIndexCollection()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "gone.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "kept.bin").ResidentData(200))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var (firstPeek, secondPeek, storeWeak) = CaptureEvictedPeekPair(scanner, source, image);

        // Two other volumes evict T: from the 2-volume LRU cache.
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"U:\"), 'U', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);
        var cachedWithTwo = scanner.HasUsnCacheFor(@"T:\");
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"V:\"), 'V', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        ForceFullGc();

        var firstDelta = MftScanner.AcknowledgeUsnResult(firstPeek);
        var secondDelta = MftScanner.AcknowledgeUsnResult(secondPeek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cachedWithTwo, Is.True);
            Assert.That(scanner.HasUsnCacheFor(@"T:\"), Is.False);
            Assert.That(storeWeak.TryGetTarget(out _), Is.False);
            Assert.That(firstPeek.UsnLostMarks, Is.EqualTo(1));
            Assert.That(secondPeek.UsnLostMarks, Is.EqualTo(1));
            Assert.That(firstDelta, Is.EqualTo(1));
            Assert.That(secondDelta, Is.Zero);
        }
    }

    [Test]
    public void ResolveSubtreeRoot_ClonedSubtreeWithRehomedHardlink_StartsWithoutDeletedMarks()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(22, new MftRecordBuilder().FileName(21, 1, "kept.bin").ResidentData(100))
            .Record(
                23,
                new MftRecordBuilder()
                    .FileName(20, 1, "primary.bin")
                    .FileName(21, 1, "alias.bin")
                    .ResidentData(64))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        cold.Root.SubDirectories.Single(static x => x.Name == "Sub").Files.Single(static x => x.Name == "kept.bin").Delete();
        cold.Root.SubDirectories.Single(static x => x.Name == "Other").Files.Single(static x => x.Name == "primary.bin").Delete();

        var cloned = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(cloned.Root.Store, Is.Not.SameAs(cold.Root.Store));
            Assert.That(cloned.Root.Files.Single(static x => x.Name == "kept.bin").IsDeleted, Is.False);
            Assert.That(cloned.Root.Files.Single(static x => x.Name == "alias.bin").IsDeleted, Is.False);
        }
    }

    [Test]
    public void RestoreRecursiveExcluding_RestoresOutsideExcludedSubtrees_AndPreservesExcludedMarksAndTotals()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(20, 1, "Child"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(20, 1, "Sibling"))
            .Record(23, new MftRecordBuilder().FileName(20, 1, "kept.bin").ResidentData(100))
            .Record(24, new MftRecordBuilder().FileName(21, 1, "child.bin").ResidentData(200))
            .Record(25, new MftRecordBuilder().FileName(22, 1, "sib.bin").ResidentData(300))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);

        var sub = cold.Root.SubDirectories.Single(static x => x.Name == "Sub");
        var child = sub.SubDirectories.Single(static x => x.Name == "Child");
        var sibling = sub.SubDirectories.Single(static x => x.Name == "Sibling");

        sub.Delete();
        sub.RestoreRecursiveExcluding(new HashSet<int> { child.DirIndex });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sub.IsDeleted, Is.False);
            Assert.That(sub.Files.Single().IsDeleted, Is.False);
            Assert.That(sibling.IsDeleted, Is.False);
            Assert.That(sibling.Files.Single().IsDeleted, Is.False);
            Assert.That(child.IsDeleted, Is.True);
            Assert.That(child.Files.Single().IsDeleted, Is.True);
            Assert.That(sub.TotalSize, Is.EqualTo(600));
            Assert.That(sub.TotalFileCount, Is.EqualTo(3));
            Assert.That(sub.TotalDirectoryCount, Is.EqualTo(2));
        }

        sub.RestoreRecursiveExcluding(new HashSet<int>());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(child.IsDeleted, Is.False);
            Assert.That(child.Files.Single().IsDeleted, Is.False);
        }
    }

    [Test]
    public void FrnIdentitySideTables_KeepFileEntry32Bytes_PopulateColdUsnAndClones_AndTrackReplacements()
    {
        Assert.That(Unsafe.SizeOf<FileEntry>(), Is.EqualTo(32));

        var manualStore = new ScanTreeStore();
        var manualDir = new DirectorySpace("Manual", null, DateTime.UnixEpoch, DateTime.UnixEpoch);
        var manualFile = manualDir.AddFile("plain.bin", 10, DateTime.UnixEpoch, DateTime.UnixEpoch);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(manualStore.SnapshotSequence, Is.Zero);
            Assert.That(manualDir.TryGetIdentity(out _), Is.False);
            Assert.That(manualFile.TryGetIdentity(out _), Is.False);
        }

        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(22, new MftRecordBuilder().FileName(21, 1, "gone.bin").ResidentData(200))
            .Record(
                23,
                new MftRecordBuilder()
                    .FileName(20, 1, "primary.bin")
                    .FileName(21, 1, "alias.bin")
                    .ResidentData(64))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var subOnRoot = cold.Root.SubDirectories.Single(static x => x.Name == "Sub");
        var goneCold = subOnRoot.Files.Single(static x => x.Name == "gone.bin");

        var cloneBefore = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);
        var goneCloneBefore = cloneBefore.Root.Files.Single(static x => x.Name == "gone.bin");
        var aliasCloneBefore = cloneBefore.Root.Files.Single(static x => x.Name == "alias.bin");

        Assert.That(cold.Root.TryGetIdentity(out var rootId), Is.True);
        Assert.That(rootId, Is.EqualTo(MakeFrn(MftLayout.RootRecord, 1)));
        Assert.That(subOnRoot.TryGetIdentity(out var subId), Is.True);
        Assert.That(subId, Is.EqualTo(MakeFrn(21, 1)));
        Assert.That(goneCold.TryGetIdentity(out var goneColdId), Is.True);
        Assert.That(goneColdId, Is.EqualTo(MakeFrn(22, 1)));
        Assert.That(cloneBefore.Root.TryGetIdentity(out var subCloneId), Is.True);
        Assert.That(subCloneId, Is.EqualTo(MakeFrn(21, 1)));
        Assert.That(goneCloneBefore.TryGetIdentity(out var goneCloneId), Is.True);
        Assert.That(goneCloneId, Is.EqualTo(MakeFrn(22, 1)));
        Assert.That(aliasCloneBefore.TryGetIdentity(out var aliasCloneId), Is.True);
        Assert.That(aliasCloneId, Is.EqualTo(MakeFrn(23, 1)));

        source.RemoveRecord(22);
        source.SetRecord(
            30,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 2,
                PrimaryParent = 21,
                PrimaryParentSequence = 1,
                PrimaryName = "gone.bin",
                Size = 990,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.SetRecord(
            31,
            new MftUsnRecord
            {
                Exists = true,
                Sequence = 3,
                PrimaryParent = 21,
                PrimaryParentSequence = 1,
                PrimaryName = "added.bin",
                Size = 50,
                SizeKnown = true,
                TotalNameCount = 1,
            });
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(30, 2), FileCreateReason | CloseReason);
        source.QueueEvent(MakeFrn(31, 3), FileCreateReason | CloseReason);
        source.AdvanceUsn(200);

        var cloneAfter = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);
        var goneCloneAfter = cloneAfter.Root.Files.Single(static x => x.Name == "gone.bin");
        var addedCloneAfter = cloneAfter.Root.Files.Single(static x => x.Name == "added.bin");
        var goneLiveAfter = subOnRoot.Files.Single(static x => x.Name == "gone.bin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(goneCloneAfter.TryGetIdentity(out var goneAfterId), Is.True);
            Assert.That(goneAfterId, Is.EqualTo(MakeFrn(30, 2)));
            Assert.That(goneAfterId, Is.Not.EqualTo(goneCloneId));
            Assert.That(addedCloneAfter.TryGetIdentity(out var addedId), Is.True);
            Assert.That(addedId, Is.EqualTo(MakeFrn(31, 3)));
            Assert.That(goneLiveAfter.TryGetIdentity(out var goneLiveId), Is.True);
            Assert.That(goneLiveId, Is.EqualTo(MakeFrn(30, 2)));
        }
    }

    [Test]
    public void UsnLostMarksLedger_AnchoredOnStore_SurvivesEvictionAndSlotInvalidation_WhileIndexIsCollectible()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(21, new MftRecordBuilder().FileName(20, 1, "gone.bin").ResidentData(100))
            .Record(22, new MftRecordBuilder().FileName(20, 1, "kept.bin").ResidentData(200))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var (store, subDirIndex, subGen, indexWeak) = CreateLiveStoreWithDetachedSubLostMark(image, source);

        ForceFullGc();

        var ledger = store.UsnLostMarksLedger;
        Assert.That(ledger, Is.Not.Null);
        Assert.That(indexWeak.TryGetTarget(out _), Is.False);
        Assert.That(ledger!.GetSlotGeneration(subDirIndex), Is.Zero);
        Assert.That(ledger.ConsumeUnacknowledged(subDirIndex, subGen), Is.EqualTo(1));
        Assert.That(ledger.ConsumeUnacknowledged(subDirIndex, subGen), Is.Zero);

        ledger.AssignFreshSlotGeneration(subDirIndex);
        var reusedGen = ledger.GetSlotGeneration(subDirIndex);
        Assert.That(reusedGen, Is.GreaterThan(0));
        Assert.That(reusedGen, Is.Not.EqualTo(subGen));
        Assert.That(ledger.ConsumeUnacknowledged(subDirIndex, subGen), Is.Zero);
    }

    [Test]
    public void SnapshotSequence_StrictlyIncreasesAcrossColdMftUsnRefreshClonesAndFallbackDirectoryScan()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(22, new MftRecordBuilder().FileName(21, 1, "kept.bin").ResidentData(100))
            .Record(
                23,
                new MftRecordBuilder()
                    .FileName(20, 1, "primary.bin")
                    .FileName(21, 1, "alias.bin")
                    .ResidentData(64))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var seqCold = cold.Root.Store!.SnapshotSequence;

        source.AdvanceUsn(200);
        var warm = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null);
        var seqWarm = warm.Root.Store!.SnapshotSequence;

        var clone1 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);
        var clone2 = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null);
        var seqClone1 = clone1.Root.Store!.SnapshotSequence;
        var seqClone2 = clone2.Root.Store!.SnapshotSequence;

        var tempDir = Directory.CreateTempSubdirectory("spacesnoop-seq-");
        try
        {
            File.WriteAllBytes(Path.Combine(tempDir.FullName, "a.bin"), [1, 2, 3]);
            var dirRoot = new DiskSpaceCalculator().Calculate(tempDir);
            var seqFallback = dirRoot.Store!.SnapshotSequence;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(seqCold, Is.GreaterThan(0));
                Assert.That(seqWarm, Is.GreaterThan(seqCold));
                Assert.That(seqClone1, Is.GreaterThan(seqWarm));
                Assert.That(seqClone2, Is.GreaterThan(seqClone1));
                Assert.That(seqFallback, Is.GreaterThan(seqClone2));
            }
        }
        finally
        {
            tempDir.Delete(recursive: true);
        }
    }

    [Test]
    public void TryRefresh_TwoDeltaSubdirectoryMoveAcrossBranches_ReconcilesCommonAncestorAndKeepsOldParentLoss()
    {
        var image = new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Sub"))
            .Record(21, new MftRecordBuilder().AsDirectory().FileName(20, 1, "OldParent"))
            .Record(22, new MftRecordBuilder().AsDirectory().FileName(21, 1, "Child"))
            .Record(23, new MftRecordBuilder().FileName(22, 1, "inner.bin").ResidentData(100))
            .Record(24, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "Other"))
            .Build(64);

        var source = new FakeUsnSource(journalId: 100UL, serial: 1u, firstUsn: 0, nextUsn: 100);
        var scanner = CreateScanner(source);

        var rootScan = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        _ = MftScanner.AcknowledgeUsnResult(rootScan);
        var subScan = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        _ = MftScanner.AcknowledgeUsnResult(subScan);

        var subDir = rootScan.Root.SubDirectories.Single(static x => x.Name == "Sub");
        var oldParentDir = subDir.SubDirectories.Single(static x => x.Name == "OldParent");
        var childDir = oldParentDir.SubDirectories.Single(static x => x.Name == "Child");
        childDir.Files.Single(static x => x.Name == "inner.bin").Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);
        _ = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);

        source.SetRecord(
            22,
            new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = 24,
                PrimaryParentSequence = 1,
                PrimaryName = "Child",
            });
        source.QueueEvent(MakeFrn(22, 1), RenameNewNameReason | CloseReason);
        source.AdvanceUsn(300);

        var rootAfterMove = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        var subAfterMove = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        var otherDir = rootAfterMove.Root.SubDirectories.Single(static x => x.Name == "Other");
        var movedChild = otherDir.SubDirectories.Single(static x => x.Name == "Child");
        var movedInner = movedChild.Files.Single(static x => x.Name == "inner.bin");

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootAfterMove.UsnLostMarks, Is.Zero);
            Assert.That(subAfterMove.UsnLostMarks, Is.EqualTo(1));
            Assert.That(movedInner.IsDeleted, Is.True);
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (ScanTreeStore Store, int SubDirIndex, long SubGeneration, WeakReference<MftUsnVolumeIndex> IndexWeak)
        CreateLiveStoreWithDetachedSubLostMark(byte[] image, FakeUsnSource source)
    {
        var table = MftReader.Read(new MftMemoryVolume(image), 'T', 1, 4096, null, CancellationToken.None);
        var links = MftLinks.Build(table, CancellationToken.None);
        var reachable = new ulong[(table.Entries.Length + 63) >> 6];
        MftLinks.SetReachable(reachable, MftLayout.RootRecord);
        var capture = new MftUsnMaterializeCapture(table.Entries.Length);
        var root = MftScanner.Materialize(table, links, MftLayout.RootRecord, new DirectoryInfo(@"T:\"), new MftSubtreeTotals(), reachable, null, CancellationToken.None, capture);
        var store = root.Store!;
        var index = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(100UL, 0, 100, 0, 1u), table, capture);
        var indexWeak = new WeakReference<MftUsnVolumeIndex>(index);

        var subDirIndex = FindChildDirIndex(store, 0, "Sub");
        var subGen = store.UsnLostMarksLedger!.GetSlotGeneration(subDirIndex);
        _ = index.ConsumeLostMarksForRoot(subDirIndex);
        MarkFileDeletedInStore(store, subDirIndex, "gone.bin");

        source.RemoveRecord(21);
        source.RemoveRecord(22);
        source.RemoveRecord(20);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(22, 1), FileDeleteReason | CloseReason);
        source.QueueEvent(MakeFrn(20, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);
        Assert.That(index.TryRefresh(source, out _, CancellationToken.None), Is.True);

        return (store, subDirIndex, subGen, indexWeak);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (MftScanResult FirstPeek, MftScanResult SecondPeek, WeakReference<ScanTreeStore> StoreWeak) CaptureEvictedPeekPair(
        MftScanner scanner,
        FakeUsnSource source,
        byte[] image)
    {
        var cold = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.None);
        var storeWeak = new WeakReference<ScanTreeStore>(cold.Root.Store!);
        var initialSub = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        _ = MftScanner.AcknowledgeUsnResult(initialSub);
        initialSub.Root.Files.Single(static x => x.Name == "gone.bin").Delete();

        source.RemoveRecord(21);
        source.QueueEvent(MakeFrn(21, 1), FileDeleteReason | CloseReason);
        source.AdvanceUsn(200);

        var first = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);
        var second = scanner.Calculate(new MftMemoryVolume(image), new DirectoryInfo(@"T:\Sub"), 'T', 2, 4096, null, CancellationToken.None, MftUsnLostMarksMode.Peek);

        // Drop strong DirectorySpace references so only the receipts remain; ScanTreeStore must become collectible once evicted.
        return (
            first with { Root = new DirectorySpace(@"T:\Sub", null, DateTime.UnixEpoch, DateTime.UnixEpoch) },
            second with { Root = new DirectorySpace(@"T:\Sub", null, DateTime.UnixEpoch, DateTime.UnixEpoch) },
            storeWeak);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void ForceFullGc()
    {
#pragma warning disable S1215
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
#pragma warning restore S1215
    }

    private static int FindChildDirIndex(ScanTreeStore store, int parentDirIndex, string name)
    {
        for (var child = store.GetDirectoryRef(parentDirIndex).FirstChildDir; child >= 0;)
        {
            ref readonly var entry = ref store.GetDirectoryRef(child);

            if (store.Names.Equals(entry.NameId, name, StringComparison.Ordinal))
            {
                return child;
            }

            child = entry.NextSiblingDir;
        }

        return -1;
    }

    private static void MarkFileDeletedInStore(ScanTreeStore store, int dirIndex, string fileName)
    {
        ref readonly var dir = ref store.GetDirectoryRef(dirIndex);
        var files = store.GetWritableSpan(dir.FileStart, dir.FileCount);

        for (var i = 0; i < files.Length; i++)
        {
            if (store.Names.Equals(files[i].NameId, fileName, StringComparison.Ordinal))
            {
                files[i].State = SpaceState.Deleted;
                return;
            }
        }

        Assert.Fail($"Файл «{fileName}» не найден в слоте каталога {dirIndex}.");
    }

    private static MftScanner CreateScanner(FakeUsnSource source, int maxDeltaRecords = MftUsnVolumeIndex.DefaultMaxDeltaRecords)
    {
        return new(
            null,
            (char _, out IMftUsnSource? opened, out MftUsnErrorKind error, out int win32) =>
            {
                opened = source;
                error = MftUsnErrorKind.None;
                win32 = 0;
                return true;
            },
            maxDeltaRecords);
    }

    private static byte[] BuildSimpleImage()
    {
        return new MftVolumeBuilder()
            .Record(MftLayout.RootRecord, new MftRecordBuilder().AsDirectory().FileName(MftLayout.RootRecord, 1, "."))
            .Record(20, new MftRecordBuilder().FileName(MftLayout.RootRecord, 1, "one.bin").ResidentData(123))
            .Build(64);
    }

    private static ulong MakeFrn(int recordNumber, ushort sequence)
    {
        return ((ulong)sequence << MftLayout.ReferenceMaskBits) | (uint)recordNumber;
    }

    private sealed class FakeUsnSource(ulong journalId, uint serial, long firstUsn, long nextUsn) : IMftUsnSource
    {
        private readonly Dictionary<int, MftUsnRecord> _records = [];
        private readonly Dictionary<int, (MftUsnErrorKind Error, int Win32)> _fetchErrors = [];
        private readonly Dictionary<ulong, long> _liveSizes = [];
        private readonly List<MftUsnEvent> _pendingEvents = [];

        public List<(ulong JournalId, long StartUsn)> ReadDeltaCalls { get; } = [];

        public List<MftUsnErrorKind> ReadDeltaErrors { get; } = [];

        public int PendingEventCount => _pendingEvents.Count;

        public ulong JournalId { get; set; } = journalId;

        public uint VolumeSerial { get; set; } = serial;

        public long FirstUsn { get; set; } = firstUsn;

        public long NextUsn { get; private set; } = nextUsn;

        public (MftUsnErrorKind Error, int Win32)? ReadError { get; set; }

        public Action? OnDispose { get; set; }

        public Action? OnReadDelta { get; set; }

        public void SetRecord(int rec, MftUsnRecord record)
        {
            _records[rec] = record;
            _fetchErrors.Remove(rec);
        }

        public void RemoveRecord(int rec)
        {
            _records.Remove(rec);
            _fetchErrors.Remove(rec);
        }

        public void SetFetchError(int rec, MftUsnErrorKind error, int win32)
        {
            _fetchErrors[rec] = (error, win32);
        }

        public void SetLiveSize(ulong frn, long size)
        {
            _liveSizes[frn] = size;
        }

        public void RemoveLiveSize(ulong frn)
        {
            _liveSizes.Remove(frn);
        }

        public void QueueEvent(ulong frn, uint reason)
        {
            _pendingEvents.Add(new(frn, reason));
        }

        public void AdvanceUsn(long newNextUsn)
        {
            NextUsn = newNextUsn;
        }

        public bool TryQueryJournal(out MftUsnJournalInfo info, out MftUsnErrorKind error, out int win32Error)
        {
            info = new(JournalId, FirstUsn, NextUsn, FirstUsn, VolumeSerial);
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryReadDelta(
            ulong journalId,
            long startUsn,
            int maxEvents,
            List<MftUsnEvent> destination,
            out long nextUsn,
            out MftUsnErrorKind error,
            out int win32Error,
            CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            OnReadDelta?.Invoke();
            cancel.ThrowIfCancellationRequested();
            ReadDeltaCalls.Add((journalId, startUsn));

            if (ReadError is { } err)
            {
                ReadError = null;
                nextUsn = startUsn;
                error = err.Error;
                win32Error = err.Win32;
                ReadDeltaErrors.Add(error);
                return false;
            }

            if (journalId != JournalId)
            {
                nextUsn = startUsn;
                error = MftUsnErrorKind.InvalidParameter;
                win32Error = 87;
                ReadDeltaErrors.Add(error);
                return false;
            }

            while (_pendingEvents.Count > 0)
            {
                destination.Add(_pendingEvents[0]);
                _pendingEvents.RemoveAt(0);

                if (maxEvents > 0 && destination.Count > maxEvents)
                {
                    nextUsn = startUsn;
                    error = MftUsnErrorKind.DeltaLimitExceeded;
                    win32Error = 0;
                    ReadDeltaErrors.Add(error);
                    return false;
                }
            }

            nextUsn = NextUsn;
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryFetchFileRecord(int recordNumber, out MftUsnRecord record, out MftUsnErrorKind error, out int win32Error)
        {
            if (_fetchErrors.TryGetValue(recordNumber, out var injected))
            {
                record = default;
                error = injected.Error;
                win32Error = injected.Win32;
                return false;
            }

            record = _records.TryGetValue(recordNumber, out var rec) ? rec : default;
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryQueryLiveFileSize(ulong frn, out long size)
        {
            return _liveSizes.TryGetValue(frn, out size);
        }

        public void Dispose()
        {
            OnDispose?.Invoke();
        }
    }
}
