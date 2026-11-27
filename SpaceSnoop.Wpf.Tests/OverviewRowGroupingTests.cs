using MahApps.Metro.IconPacks;
using SpaceSnoop.Core;
using SpaceSnoop.Core.Domain;
using SpaceSnoop.Wpf.ViewModels.Overview;
using SpaceSnoop.Wpf.ViewModels.Sync;

namespace SpaceSnoop.Wpf.Tests;

public class OverviewRowGroupingTests
{
    [Test]
    public void Профили_с_изменениями_показываются_перед_группой_без_изменений()
    {
        var unchanged = Row();
        unchanged.Status = OverviewRunStatus.Compared;

        var changed = Row();
        changed.LeftOnlyCount = 3;
        changed.Status = OverviewRunStatus.Compared;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(changed.GroupOrder, Is.LessThan(unchanged.GroupOrder));
            Assert.That(unchanged.GroupKey, Is.EqualTo("Без изменений"));
            Assert.That(changed.GroupKey, Is.EqualTo("Профили"));
        }
    }

    [TestCase(OverviewRunStatus.Compared, 0, 0, 0, 0, ExpectedResult = true)]
    [TestCase(OverviewRunStatus.Compared, 1, 0, 0, 0, ExpectedResult = false)]
    [TestCase(OverviewRunStatus.Synced, 0, 0, 0, 0, ExpectedResult = true)]
    [TestCase(OverviewRunStatus.Synced, 0, 1, 0, 0, ExpectedResult = false)]
    [TestCase(OverviewRunStatus.Synced, 0, 0, 1, 0, ExpectedResult = false)]
    [TestCase(OverviewRunStatus.Synced, 0, 0, 0, 1, ExpectedResult = false)]
    [TestCase(OverviewRunStatus.None, 0, 0, 0, 0, ExpectedResult = false)]
    [TestCase(OverviewRunStatus.Error, 0, 0, 0, 0, ExpectedResult = false)]
    [TestCase(OverviewRunStatus.Cancelled, 0, 0, 0, 0, ExpectedResult = false)]
    public bool IsUnchanged_отражает_статус_и_счётчики(OverviewRunStatus status, int diff, int copied, int deleted, int errors)
    {
        var row = Row();
        row.LeftOnlyCount = diff;
        row.SyncCopied = copied;
        row.SyncDeleted = deleted;
        row.SyncErrors = errors;
        row.Status = status;

        return row.IsUnchanged;
    }

    [Test]
    public void Итог_строки_называет_расхождения_и_прерванную_проверку()
    {
        var mismatched = Row();
        mismatched.SyncCopied = 4;
        mismatched.SyncMismatches = 2;
        mismatched.SyncVerify = SyncVerifyState.Completed;
        mismatched.Status = OverviewRunStatus.Synced;

        var interrupted = Row();
        interrupted.SyncVerify = SyncVerifyState.Interrupted;
        interrupted.Status = OverviewRunStatus.Synced;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(mismatched.StatusText, Is.EqualTo("Синхронизировано: скопировано 4 · расхождений 2"));
            Assert.That(interrupted.StatusText, Is.EqualTo("Синхронизировано: проверка прервана"));
        }
    }

    [TestCase(SyncVerifyState.Completed, 0, true)]
    [TestCase(SyncVerifyState.Completed, 2, false)]
    [TestCase(SyncVerifyState.Interrupted, 0, false)]
    public void Расхождения_и_прерванная_проверка_выводят_строку_из_группы_без_изменений(SyncVerifyState verify, int mismatches, bool unchanged)
    {
        var row = Row();
        row.SyncMismatches = mismatches;
        row.SyncVerify = verify;
        row.Status = OverviewRunStatus.Synced;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(row.IsUnchanged, Is.EqualTo(unchanged));
            Assert.That(row.SyncHadErrors, Is.EqualTo(!unchanged));
            Assert.That(row.StatusIconKind, Is.EqualTo(unchanged ? PackIconLucideKind.FolderCheck : PackIconLucideKind.TriangleAlert));
        }
    }

    [Test]
    public void Отменённый_отчёт_переводит_строку_в_Cancelled_и_не_считает_её_без_изменений()
    {
        var partial = Row();
        var partialReport = new SyncReport { CopiedCount = 2, DeletedCount = 1 };
        partialReport.MarkCancelled();
        partial.ApplySyncReport(partialReport, SyncVerifyState.Interrupted);

        var empty = Row();
        var emptyReport = new SyncReport();
        emptyReport.MarkCancelled();
        empty.ApplySyncReport(emptyReport, SyncVerifyState.None);

        var errored = Row();
        var erroredReport = new SyncReport { DeletedCount = 1 };
        erroredReport.Errors.Add(new("a.txt", SyncAction.DeleteRight, "отказано"));
        erroredReport.MarkCancelled();
        errored.ApplySyncReport(erroredReport, SyncVerifyState.Interrupted);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(partial.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
            Assert.That(partial.StatusText, Is.EqualTo("Синхронизация отменена: скопировано 2 · удалено 1"));
            Assert.That(partial.StatusIconKind, Is.EqualTo(PackIconLucideKind.OctagonAlert));
            Assert.That(partial.SyncHadErrors, Is.False);
            Assert.That(partial.IsUnchanged, Is.False);
            Assert.That(partial.GroupOrder, Is.EqualTo(0));
            Assert.That(partial.GroupKey, Is.EqualTo("Профили"));

            Assert.That(empty.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
            Assert.That(empty.StatusText, Is.EqualTo("Синхронизация отменена"));
            Assert.That(empty.IsUnchanged, Is.False);

            Assert.That(errored.Status, Is.EqualTo(OverviewRunStatus.Cancelled));
            Assert.That(errored.SyncHadErrors, Is.True);
            Assert.That(errored.StatusText, Is.EqualTo("Синхронизация отменена: удалено 1 · ошибок 1"));
        }
    }

    private static OverviewRowViewModel Row()
    {
        return new(
            new()
            {
                Left = "l",
                Right = "r",
            },
            static (_, _) =>
            {
            },
            static () =>
            {
            });
    }
}
