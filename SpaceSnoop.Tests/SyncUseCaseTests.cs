using Microsoft.Extensions.Logging.Abstractions;
using SpaceSnoop.Core;
using SpaceSnoop.Core.Domain;
using SpaceSnoop.Core.UseCases;

namespace SpaceSnoop.Tests;

[TestFixture]
public class SyncUseCaseTests
{
    private string _tempDir = null!;
    private string _leftDir = null!;
    private string _rightDir = null!;

    [SetUp]
    public void SetUp()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"SpaceSnoopTest_{Guid.NewGuid():N}");
        _leftDir = Path.Combine(_tempDir, "left");
        _rightDir = Path.Combine(_tempDir, "right");
        Directory.CreateDirectory(_leftDir);
        Directory.CreateDirectory(_rightDir);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, true);
        }
    }

    [TestCase(true, ExpectedResult = true)]
    [TestCase(false, ExpectedResult = false)]
    public bool Синхронизация_помечает_отчёт_проверенным_только_по_запросу(bool verify)
    {
        File.WriteAllText(Path.Combine(_leftDir, "a.txt"), "данные");

        var root = new DirectoryComparison("root", "");
        root.Files.Add(
            new("a.txt", "a.txt")
            {
                Status = ComparisonStatus.LeftOnly,
                Action = SyncAction.CopyToRight,
            });

        var comparison = new ComparisonResult(_leftDir, _rightDir, root);
        var report = Sync().Execute(new(comparison, VerifyAfterSync: verify), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.SuccessCount, Is.EqualTo(1));
            Assert.That(report.Mismatches, Is.Empty);
        }

        return report.Verified;
    }

    [TestCase(SyncConflictPolicy.SkipUnresolved, ExpectedResult = SyncAction.Skip)]
    [TestCase(SyncConflictPolicy.None, ExpectedResult = SyncAction.None)]
    public SyncAction Синхронизация_разрешает_конфликты_только_по_политике(SyncConflictPolicy policy)
    {
        var root = new DirectoryComparison("root", "");
        root.Files.Add(
            new("a.txt", "a.txt")
            {
                Status = ComparisonStatus.Conflict,
                Action = SyncAction.None,
            });

        var comparison = new ComparisonResult(_leftDir, _rightDir, root);
        Sync().Execute(new(comparison, policy), CancellationToken.None);

        return root.Files.Single().Action;
    }

    [Test]
    public void Сравнение_обрезает_пробелы_вокруг_путей()
    {
        File.WriteAllText(Path.Combine(_leftDir, "a.txt"), "данные");

        var result = Compare().Execute(new($"  {_leftDir} ", $" {_rightDir}  ", string.Empty, SyncMode.LeftToRight, SyncWinner.Newest, false), CancellationToken.None);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(result.LeftPath, Is.EqualTo(_leftDir));
            Assert.That(result.RightPath, Is.EqualTo(_rightDir));
            Assert.That(result.Root.Files, Has.Count.EqualTo(1));
        }
    }

    [TestCase(SyncMode.LeftToRight, false, SyncWinner.Newest, ExpectedResult = SyncAction.CopyToRight)]
    [TestCase(SyncMode.RightToLeft, false, SyncWinner.Newest, ExpectedResult = SyncAction.Skip)]
    [TestCase(SyncMode.RightToLeft, true, SyncWinner.Newest, ExpectedResult = SyncAction.DeleteLeft)]
    [TestCase(SyncMode.Bidirectional, false, SyncWinner.Right, ExpectedResult = SyncAction.CopyToRight)]
    [TestCase(SyncMode.Bidirectional, true, SyncWinner.Right, ExpectedResult = SyncAction.DeleteLeft)]
    public SyncAction Сравнение_применяет_режим_зеркало_и_победителя(SyncMode mode, bool mirror, SyncWinner winner)
    {
        File.WriteAllText(Path.Combine(_leftDir, "a.txt"), "данные");

        var result = Compare().Execute(new(_leftDir, _rightDir, string.Empty, mode, winner, mirror), CancellationToken.None);

        return result.Root.Files[0].Action;
    }

    [Test]
    public void Сравнение_строит_фильтр_исключений_из_строки_запроса()
    {
        File.WriteAllText(Path.Combine(_leftDir, "keep.txt"), "данные");
        File.WriteAllText(Path.Combine(_leftDir, "skip.tmp"), "данные");

        var result = Compare().Execute(new(_leftDir, _rightDir, "*.tmp", SyncMode.LeftToRight, SyncWinner.Newest, false), CancellationToken.None);

        Assert.That(
            result.Root.Files.Select(file => file.Name),
            Is.EqualTo(
                new[]
                {
                    "keep.txt",
                }));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Отмена_при_удалении_возвращает_частичный_отчёт_и_сохраняет_остальные_файлы(bool supportsRecycleBin)
    {
        File.WriteAllText(Path.Combine(_rightDir, "01.txt"), "payload");
        File.WriteAllText(Path.Combine(_rightDir, "02.txt"), "payload");
        File.WriteAllText(Path.Combine(_rightDir, "03.txt"), "payload");

        var comparison = Compare().Execute(new(_leftDir, _rightDir, string.Empty, SyncMode.LeftToRight, SyncWinner.Newest, Mirror: true), CancellationToken.None);
        var sync = new ExecuteSyncUseCase(NullLogger<SyncEngine>.Instance, _ => supportsRecycleBin);
        using var cts = new CancellationTokenSource();
        var progress = new InlineProgress(_ => cts.Cancel());

        var report = sync.Execute(
            new(comparison, SyncConflictPolicy.None, SyncDeleteUi.Silent, VerifyAfterSync: true, RecycleOverwritten: false, AllowPermanentNetworkDelete: !supportsRecycleBin),
            cts.Token,
            progress);

        var remaining = Directory.GetFiles(_rightDir);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Cancelled, Is.True);
            Assert.That(report.Verified, Is.False);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.DeletedCount, Is.EqualTo(1));
            Assert.That(report.Applied, Has.Count.EqualTo(1));
            Assert.That(report.DeletedBytes, Is.EqualTo(7));
            Assert.That(remaining, Has.Length.EqualTo(2));
        }
    }

    [Test]
    public void Отмена_при_безвозвратном_удалении_подкаталога_возвращает_частичный_отчёт()
    {
        var doomedDir = Directory.CreateDirectory(Path.Combine(_rightDir, "extra")).FullName;
        File.WriteAllText(Path.Combine(doomedDir, "01.txt"), "payload");
        File.WriteAllText(Path.Combine(doomedDir, "02.txt"), "payload");
        File.WriteAllText(Path.Combine(doomedDir, "03.txt"), "payload");

        var comparison = Compare().Execute(new(_leftDir, _rightDir, string.Empty, SyncMode.LeftToRight, SyncWinner.Newest, Mirror: true), CancellationToken.None);
        var sync = new ExecuteSyncUseCase(NullLogger<SyncEngine>.Instance, static _ => false);
        using var cts = new CancellationTokenSource();
        var progress = new InlineProgress(_ => cts.Cancel());

        var report = sync.Execute(
            new(comparison, SyncConflictPolicy.None, SyncDeleteUi.Silent, VerifyAfterSync: true, RecycleOverwritten: false, AllowPermanentNetworkDelete: true),
            cts.Token,
            progress);

        var remaining = Directory.GetFiles(doomedDir);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Cancelled, Is.True);
            Assert.That(report.Verified, Is.False);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.DeletedCount, Is.EqualTo(1));
            Assert.That(report.Applied, Has.Count.EqualTo(1));
            Assert.That(report.DeletedBytes, Is.EqualTo(7));
            Assert.That(remaining, Has.Length.EqualTo(2));
        }
    }

    [Test]
    public void Отмена_после_копирования_первого_файла_возвращает_частичный_отчёт()
    {
        File.WriteAllText(Path.Combine(_leftDir, "01.txt"), "payload");
        File.WriteAllText(Path.Combine(_leftDir, "02.txt"), "payload");

        var comparison = Compare().Execute(new(_leftDir, _rightDir, string.Empty, SyncMode.LeftToRight, SyncWinner.Newest, Mirror: false), CancellationToken.None);
        using var cts = new CancellationTokenSource();
        var progress = new InlineProgress(update =>
        {
            if (update.Completed >= 1)
            {
                cts.Cancel();
            }
        });

        var report = Sync().Execute(
            new(comparison, VerifyAfterSync: true),
            cts.Token,
            progress);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Cancelled, Is.True);
            Assert.That(report.Verified, Is.False);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.CopiedCount, Is.EqualTo(1));
            Assert.That(report.Applied, Has.Count.EqualTo(1));
            Assert.That(Directory.GetFiles(_rightDir), Has.Length.EqualTo(1));
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Отмена_сразу_после_последнего_удаления_помечает_отчёт_отменённым(bool verifyAfterSync)
    {
        File.WriteAllText(Path.Combine(_rightDir, "last.txt"), "payload");

        var comparison = Compare().Execute(new(_leftDir, _rightDir, string.Empty, SyncMode.LeftToRight, SyncWinner.Newest, Mirror: true), CancellationToken.None);
        var sync = new ExecuteSyncUseCase(NullLogger<SyncEngine>.Instance, static _ => false);
        using var cts = new CancellationTokenSource();
        var progress = new InlineProgress(_ => cts.Cancel());

        var report = sync.Execute(
            new(comparison, SyncConflictPolicy.None, SyncDeleteUi.Silent, VerifyAfterSync: verifyAfterSync, RecycleOverwritten: false, AllowPermanentNetworkDelete: true),
            cts.Token,
            progress);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Cancelled, Is.True);
            Assert.That(report.Verified, Is.False);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.DeletedCount, Is.EqualTo(1));
            Assert.That(report.Applied, Has.Count.EqualTo(1));
            Assert.That(Directory.GetFiles(_rightDir), Is.Empty);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void Отмена_сразу_после_последнего_копирования_помечает_отчёт_отменённым(bool verifyAfterSync)
    {
        File.WriteAllText(Path.Combine(_leftDir, "last.txt"), "payload");

        var comparison = Compare().Execute(new(_leftDir, _rightDir, string.Empty, SyncMode.LeftToRight, SyncWinner.Newest, Mirror: false), CancellationToken.None);
        using var cts = new CancellationTokenSource();
        var progress = new InlineProgress(update =>
        {
            if (update.Completed >= 1)
            {
                cts.Cancel();
            }
        });

        var report = Sync().Execute(
            new(comparison, VerifyAfterSync: verifyAfterSync),
            cts.Token,
            progress);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(report.Cancelled, Is.True);
            Assert.That(report.Verified, Is.False);
            Assert.That(report.Errors, Is.Empty);
            Assert.That(report.CopiedCount, Is.EqualTo(1));
            Assert.That(report.Applied, Has.Count.EqualTo(1));
            Assert.That(Directory.GetFiles(_rightDir), Has.Length.EqualTo(1));
        }
    }

    private static CompareDirectoriesUseCase Compare()
    {
        return new(NullLogger<DirectoryComparer>.Instance);
    }

    private static ExecuteSyncUseCase Sync()
    {
        return new(NullLogger<SyncEngine>.Instance);
    }
}
