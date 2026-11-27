using KeepShell.Testing;
using MahApps.Metro.IconPacks;
using Microsoft.Extensions.Logging.Abstractions;
using SpaceSnoop.Core;
using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Bootstrap.Schedule;
using SpaceSnoop.Wpf.ViewModels.Overview;
using SpaceSnoop.Wpf.ViewModels.Sync;

namespace SpaceSnoop.Wpf.Tests;

[NonParallelizable]
public class OverviewPipelineTests
{
    private string _root = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "ss_overview_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [TestCase(0, true, true, null)]
    [TestCase(0, true, false, null)]
    [TestCase(0, false, true, OverviewRunStatus.Unavailable)]
    [TestCase(1, false, true, null)]
    [TestCase(1, true, false, OverviewRunStatus.Unavailable)]
    [TestCase(2, true, false, null)]
    [TestCase(2, false, true, null)]
    [TestCase(2, false, false, OverviewRunStatus.Unavailable)]
    public void Необходимые_для_сравнения_каталоги_зависят_от_направления(
        int mode,
        bool leftExists,
        bool rightExists,
        OverviewRunStatus? expected)
    {
        var profile = new SyncProfile
        {
            Left = leftExists ? Make("left") : Path.Combine(_root, "noleft"),
            Right = rightExists ? Make("right") : Path.Combine(_root, "noright"),
            Mode = mode,
        };

        Assert.That(OverviewPipeline.Classify(profile)?.Status, Is.EqualTo(expected));
    }

    [Test]
    public void Вложенные_каталоги_дают_Overlap()
    {
        var left = Make("left");
        var nested = Path.Combine(left, "inner");
        Directory.CreateDirectory(nested);
        var profile = new SyncProfile
        {
            Left = left,
            Right = nested,
        };

        Assert.That(OverviewPipeline.Classify(profile), Is.EqualTo(new OverviewPreflight(OverviewRunStatus.Overlap, SyncRoots.OverlapMessage)));
    }

    [Test]
    public async Task Отмена_во_время_предпроверки_последней_строки_отменяет_сравнение_всех()
    {
        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "one",
                    Name = "Один",
                    Left = Path.Combine(_root, "missing"),
                    Right = Make("right"),
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var batch = overview.Batch;
        batch.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OverviewBatchViewModel.StatusCaption) && batch.StatusCaption.StartsWith("Пара 1 из 1", StringComparison.Ordinal))
            {
                batch.CancelOperationCommand.Execute(null);
            }
        };

        await batch.CompareAllCommand.ExecuteAsync(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(batch.StatusCaption, Is.EqualTo("Сравнение отменено."));
            Assert.That(overview.Rows.Rows.Single().Status, Is.EqualTo(OverviewRunStatus.None));
        }
    }

    [Test]
    public void Пустой_обзор_ведёт_создавать_профиль_на_страницу_расписания()
    {
        var settings = new MemorySettings();
        var navigator = new FakeAppNavigator();

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            navigator);

        overview.CreateProfileCommand.Execute(null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(overview.Rows.HasRows, Is.False);
            Assert.That(navigator.LastSection, Is.EqualTo(SectionKey.Schedule));
        }
    }

    [Test]
    public void Пустой_путь_даёт_Unavailable()
    {
        var profile = new SyncProfile
        {
            Left = string.Empty,
            Right = Make("right"),
        };

        Assert.That(OverviewPipeline.Classify(profile)?.Status, Is.EqualTo(OverviewRunStatus.Unavailable));
    }

    [Test]
    public async Task Синхронизация_зеркала_проверяет_пустоту_источника_вне_потока_интерфейса()
    {
        var left = Make("left");
        var right = Make("right");
        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "mirror",
                    Name = "Зеркало",
                    Left = left,
                    Right = right,
                    Mode = 0,
                    Mirror = true,
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(showResult: true),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var previous = OverviewPipeline.DirectoryEmpty;
        var callerThread = Environment.CurrentManagedThreadId;
        var probeThread = 0;

        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        OverviewPipeline.DirectoryEmpty = _ =>
        {
            Interlocked.Exchange(ref probeThread, Environment.CurrentManagedThreadId);
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
            return true;
        };

        try
        {
            var row = overview.Rows.Rows.Single();
            var run = overview.Batch.SyncRowCommand.ExecuteAsync(row);

            Assert.That(entered.Wait(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(Volatile.Read(ref probeThread), Is.Not.EqualTo(callerThread));

            release.Set();
            await run.WaitAsync(TimeSpan.FromSeconds(5));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(row.Status, Is.EqualTo(OverviewRunStatus.Error));
                Assert.That(row.Error, Is.EqualTo("Зеркало отменено: источник пуст."));
            }
        }
        finally
        {
            release.Set();
            OverviewPipeline.DirectoryEmpty = previous;
        }
    }

    [Test]
    public void Классификация_для_синхронизации_отличает_пустой_и_непустой_источник_зеркала()
    {
        var left = Make("left");
        var right = Make("right");
        var profile = new SyncProfile
        {
            Left = left,
            Right = right,
            Mode = 0,
            Mirror = true,
        };

        Assert.That(OverviewPipeline.ClassifyForSync(profile), Is.EqualTo(new OverviewPreflight(OverviewRunStatus.Error, "Зеркало отменено: источник пуст.")));

        File.WriteAllText(Path.Combine(left, "file.txt"), "data");

        Assert.That(OverviewPipeline.ClassifyForSync(profile), Is.Null);
        Assert.That(OverviewPipeline.Classify(profile), Is.Null);
    }

    [Test]
    public async Task Ошибка_проверки_пустоты_источника_переводит_строку_в_ошибку_без_срыва_пакета()
    {
        var leftBroken = Make("left-broken");
        var rightBroken = Make("right-broken");
        var leftValid = Make("left-valid");
        var rightValid = Make("right-valid");
        await File.WriteAllTextAsync(Path.Combine(leftValid, "note.txt"), "ok");

        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "broken",
                    Name = "Сломанный",
                    Left = leftBroken,
                    Right = rightBroken,
                    Mode = 0,
                    Mirror = true,
                },
                new()
                {
                    Id = "valid",
                    Name = "Живой",
                    Left = leftValid,
                    Right = rightValid,
                    Mode = 0,
                    Mirror = false,
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(showResult: true),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var previousEmpty = OverviewPipeline.DirectoryEmpty;
        var previousLog = OverviewBatchViewModel.AppendLog;
        OverviewPipeline.DirectoryEmpty = path =>
            string.Equals(path, leftBroken, StringComparison.OrdinalIgnoreCase)
                ? throw new IOException("Сетевой путь недоступен")
                : false;
        OverviewBatchViewModel.AppendLog = static (_, _, _, _, _) => { };

        try
        {
            await overview.Batch.SyncAllCommand.ExecuteAsync(null);

            var brokenRow = overview.Rows.Rows[0];
            var validRow = overview.Rows.Rows[1];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(brokenRow.Status, Is.EqualTo(OverviewRunStatus.Error));
                Assert.That(brokenRow.Error, Is.EqualTo("Сетевой путь недоступен"));
                Assert.That(validRow.Status, Is.EqualTo(OverviewRunStatus.Synced));
            }
        }
        finally
        {
            OverviewPipeline.DirectoryEmpty = previousEmpty;
            OverviewBatchViewModel.AppendLog = previousLog;
        }
    }

    [Test]
    public async Task Запись_журнала_при_синхронизации_строки_обзора_выполняется_вне_потока_интерфейса()
    {
        var left = Make("left");
        var right = Make("right");
        await File.WriteAllTextAsync(Path.Combine(left, "item.txt"), "payload");

        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "one",
                    Name = "Один",
                    Left = left,
                    Right = right,
                    Mode = 0,
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(showResult: true),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var previousLog = OverviewBatchViewModel.AppendLog;
        var callerThread = Environment.CurrentManagedThreadId;
        var logThread = 0;

        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        OverviewBatchViewModel.AppendLog = (_, _, _, _, _) =>
        {
            Interlocked.Exchange(ref logThread, Environment.CurrentManagedThreadId);
            entered.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        };

        try
        {
            var row = overview.Rows.Rows.Single();
            var run = overview.Batch.SyncRowCommand.ExecuteAsync(row);

            Assert.That(entered.Wait(TimeSpan.FromSeconds(5)), Is.True);
            Assert.That(Volatile.Read(ref logThread), Is.Not.EqualTo(callerThread));

            release.Set();
            await run.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.That(row.Status, Is.EqualTo(OverviewRunStatus.Synced));
        }
        finally
        {
            release.Set();
            OverviewBatchViewModel.AppendLog = previousLog;
        }
    }

    [Test]
    public async Task Пропуск_строки_обзора_во_время_синхронизации_применяет_частичный_отчёт_и_продолжает_пакет()
    {
        var left1 = Make("left1");
        var right1 = Make("right1");
        var left2 = Make("left2");
        var right2 = Make("right2");
        await File.WriteAllTextAsync(Path.Combine(left1, "keep.txt"), "keep");
        await File.WriteAllTextAsync(Path.Combine(right1, "01.txt"), "first");
        await File.WriteAllTextAsync(Path.Combine(right1, "02.txt"), "second");
        await File.WriteAllTextAsync(Path.Combine(left2, "next.txt"), "next");

        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "one",
                    Name = "Один",
                    Left = left1,
                    Right = right1,
                    Mode = 0,
                    Mirror = true,
                },
                new()
                {
                    Id = "two",
                    Name = "Два",
                    Left = left2,
                    Right = right2,
                    Mode = 0,
                    Mirror = false,
                },
            ]);

        var previousProbe = SyncPlanNarrative.SupportsRecycleBin;
        var previousLog = OverviewBatchViewModel.AppendLog;
        OverviewViewModel? overview = null;
        var logged = new List<(string? Name, SyncReport Report)>();

        bool SupportsBin(string path)
        {
            if (Path.GetFileName(path) == "02.txt" && !File.Exists(Path.Combine(right1, "01.txt")))
            {
                overview?.Batch.SkipCurrentCommand.Execute(null);
            }

            return false;
        }

        SyncPlanNarrative.SupportsRecycleBin = SupportsBin;
        OverviewBatchViewModel.AppendLog = (_, name, report, _, _) => logged.Add((name, report));

        try
        {
            overview = new(
                settings,
                new NoopDialogs(showResult: true),
                new(new(), new(settings)),
                NullLogger<OverviewViewModel>.Instance,
                new(NullLogger<DirectoryComparer>.Instance),
                new(NullLogger<SyncEngine>.Instance, SupportsBin),
                new FakeAppNavigator());

            await overview.Batch.SyncAllCommand.ExecuteAsync(null);

            var row1 = overview.Rows.Rows[0];
            var row2 = overview.Rows.Rows[1];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(row1.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
                Assert.That(row1.SyncDeleted, Is.EqualTo(1));
                Assert.That(row1.SyncCopied, Is.Zero);
                Assert.That(row1.StatusText, Is.EqualTo("Синхронизация отменена: удалено 1"));
                Assert.That(row1.StatusIconKind, Is.EqualTo(PackIconLucideKind.OctagonAlert));
                Assert.That(row2.Status, Is.EqualTo(OverviewRunStatus.Synced));
                Assert.That(row2.SyncCopied, Is.EqualTo(1));
                Assert.That(logged, Has.Count.EqualTo(2));
                Assert.That(logged[0].Name, Is.EqualTo("Один"));
                Assert.That(logged[0].Report.Cancelled, Is.True);
                Assert.That(logged[0].Report.DeletedCount, Is.EqualTo(1));
                Assert.That(File.Exists(Path.Combine(right1, "01.txt")), Is.False);
                Assert.That(File.Exists(Path.Combine(right1, "02.txt")), Is.True);
                Assert.That(File.Exists(Path.Combine(right2, "next.txt")), Is.True);
            }
        }
        finally
        {
            SyncPlanNarrative.SupportsRecycleBin = previousProbe;
            OverviewBatchViewModel.AppendLog = previousLog;
        }
    }

    [Test]
    public async Task Отмена_пакетной_синхронизации_в_обзоре_сохраняет_частичный_отчёт_строки_и_останавливает_пакет()
    {
        var left1 = Make("cancel-left1");
        var right1 = Make("cancel-right1");
        var left2 = Make("cancel-left2");
        var right2 = Make("cancel-right2");
        await File.WriteAllTextAsync(Path.Combine(left1, "keep.txt"), "keep");
        await File.WriteAllTextAsync(Path.Combine(right1, "01.txt"), "first");
        await File.WriteAllTextAsync(Path.Combine(right1, "02.txt"), "second");
        await File.WriteAllTextAsync(Path.Combine(left2, "next.txt"), "next");

        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "one",
                    Name = "Один",
                    Left = left1,
                    Right = right1,
                    Mode = 0,
                    Mirror = true,
                },
                new()
                {
                    Id = "two",
                    Name = "Два",
                    Left = left2,
                    Right = right2,
                    Mode = 0,
                    Mirror = false,
                },
            ]);

        var previousProbe = SyncPlanNarrative.SupportsRecycleBin;
        var previousLog = OverviewBatchViewModel.AppendLog;
        OverviewViewModel? overview = null;
        var logged = new List<SyncReport>();

        bool SupportsBin(string path)
        {
            if (Path.GetFileName(path) == "02.txt" && !File.Exists(Path.Combine(right1, "01.txt")))
            {
                overview?.Batch.CancelOperationCommand.Execute(null);
            }

            return false;
        }

        SyncPlanNarrative.SupportsRecycleBin = SupportsBin;
        OverviewBatchViewModel.AppendLog = (_, _, report, _, _) => logged.Add(report);

        try
        {
            overview = new(
                settings,
                new NoopDialogs(showResult: true),
                new(new(), new(settings)),
                NullLogger<OverviewViewModel>.Instance,
                new(NullLogger<DirectoryComparer>.Instance),
                new(NullLogger<SyncEngine>.Instance, SupportsBin),
                new FakeAppNavigator());

            await overview.Batch.SyncAllCommand.ExecuteAsync(null);

            var row1 = overview.Rows.Rows[0];
            var row2 = overview.Rows.Rows[1];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(overview.Batch.StatusCaption, Is.EqualTo("Синхронизация отменена."));
                Assert.That(row1.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
                Assert.That(row1.SyncDeleted, Is.EqualTo(1));
                Assert.That(row1.StatusText, Is.EqualTo("Синхронизация отменена: удалено 1"));
                Assert.That(row2.Status, Is.EqualTo(OverviewRunStatus.None));
                Assert.That(logged, Has.Count.EqualTo(1));
                Assert.That(logged[0].Cancelled, Is.True);
                Assert.That(logged[0].DeletedCount, Is.EqualTo(1));
                Assert.That(File.Exists(Path.Combine(right2, "next.txt")), Is.False);
            }
        }
        finally
        {
            SyncPlanNarrative.SupportsRecycleBin = previousProbe;
            OverviewBatchViewModel.AppendLog = previousLog;
        }
    }

    [Test]
    public async Task Отмена_синхронизации_строки_в_обзоре_до_операций_сбрасывает_строку_без_записи_отчёта()
    {
        var left = Make("zero-left");
        var right = Make("zero-right");
        await File.WriteAllTextAsync(Path.Combine(left, "item.txt"), "payload");

        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "one",
                    Name = "Один",
                    Left = left,
                    Right = right,
                    Mode = 0,
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(showResult: true),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var previousLog = OverviewBatchViewModel.AppendLog;
        var logged = 0;
        OverviewBatchViewModel.AppendLog = (_, _, _, _, _) => Interlocked.Increment(ref logged);

        var row = overview.Rows.Rows.Single();
        row.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(OverviewRowViewModel.Status) && row.Status == OverviewRunStatus.Syncing)
            {
                overview.Batch.CancelOperationCommand.Execute(null);
            }
        };

        try
        {
            await overview.Batch.SyncRowCommand.ExecuteAsync(row);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(overview.Batch.StatusCaption, Is.EqualTo("Синхронизация отменена."));
                Assert.That(row.Status, Is.EqualTo(OverviewRunStatus.None));
                Assert.That(Volatile.Read(ref logged), Is.Zero);
                Assert.That(File.Exists(Path.Combine(right, "item.txt")), Is.False);
            }
        }
        finally
        {
            OverviewBatchViewModel.AppendLog = previousLog;
        }
    }

    [Test]
    public async Task Пропуск_строки_во_время_предпроверки_синхронизации_помечает_строку_пропущенной_без_предупреждения_о_переносе()
    {
        var left1 = Make("preflight-left1");
        var right1 = Make("preflight-right1");
        var left2 = Make("preflight-left2");
        var right2 = Make("preflight-right2");
        await File.WriteAllTextAsync(Path.Combine(left2, "next.txt"), "next");

        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "one",
                    Name = "Один",
                    Left = left1,
                    Right = right1,
                    Mode = 0,
                    Mirror = true,
                },
                new()
                {
                    Id = "two",
                    Name = "Два",
                    Left = left2,
                    Right = right2,
                    Mode = 0,
                    Mirror = false,
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(showResult: true),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var previousEmpty = OverviewPipeline.DirectoryEmpty;
        var previousLog = OverviewBatchViewModel.AppendLog;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var logged = 0;

        OverviewPipeline.DirectoryEmpty = path =>
        {
            if (string.Equals(path, left1, StringComparison.OrdinalIgnoreCase))
            {
                entered.Set();
                release.Wait(TimeSpan.FromSeconds(10));
            }

            return false;
        };
        OverviewBatchViewModel.AppendLog = (_, _, _, _, _) => Interlocked.Increment(ref logged);

        try
        {
            var run = overview.Batch.SyncAllCommand.ExecuteAsync(null);
            Assert.That(entered.Wait(TimeSpan.FromSeconds(5)), Is.True);

            overview.Batch.SkipCurrentCommand.Execute(null);
            await run.WaitAsync(TimeSpan.FromSeconds(5));

            var row1 = overview.Rows.Rows[0];
            var row2 = overview.Rows.Rows[1];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(row1.Status, Is.EqualTo(OverviewRunStatus.Skipped));
                Assert.That(row1.Error, Is.Null);
                Assert.That(row1.StatusText, Is.EqualTo("Пропущено"));
                Assert.That(row2.Status, Is.EqualTo(OverviewRunStatus.Synced));
                Assert.That(Volatile.Read(ref logged), Is.EqualTo(1));
            }
        }
        finally
        {
            release.Set();
            OverviewPipeline.DirectoryEmpty = previousEmpty;
            OverviewBatchViewModel.AppendLog = previousLog;
        }
    }

    [Test]
    public void Отменённый_отчёт_со_страницы_синхронизации_переводит_строку_обзора_в_Cancelled()
    {
        var settings = new MemorySettings();
        SyncProfileStore.Save(
            settings,
            [
                new()
                {
                    Id = "p1",
                    Name = "Профиль 1",
                    Left = Make("sync-left"),
                    Right = Make("sync-right"),
                },
                new()
                {
                    Id = "p2",
                    Name = "Профиль 2",
                    Left = Make("sync-left2"),
                    Right = Make("sync-right2"),
                },
            ]);

        var overview = new OverviewViewModel(
            settings,
            new NoopDialogs(),
            new(new(), new(settings)),
            NullLogger<OverviewViewModel>.Instance,
            new(NullLogger<DirectoryComparer>.Instance),
            new(NullLogger<SyncEngine>.Instance),
            new FakeAppNavigator());

        var partial = new SyncReport { DeletedCount = 1 };
        partial.MarkCancelled();
        overview.ApplyProfileRun(new("p1", null, partial, 42, SyncVerifyState.None));

        var empty = new SyncReport();
        empty.MarkCancelled();
        overview.ApplyProfileRun(new("p2", null, empty, 10, SyncVerifyState.None));

        var row1 = overview.Rows.Rows[0];
        var row2 = overview.Rows.Rows[1];

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row1.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
            Assert.That(row1.SyncDeleted, Is.EqualTo(1));
            Assert.That(row1.StatusText, Is.EqualTo("Синхронизация отменена: удалено 1"));
            Assert.That(row2.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
            Assert.That(row2.StatusText, Is.EqualTo("Синхронизация отменена"));
        }
    }

    private string Make(string name)
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(path);
        return path;
    }
}
