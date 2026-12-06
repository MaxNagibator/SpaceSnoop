using System.Text.Json;
using SpaceSnoop.Core;
using SpaceSnoop.Core.Domain;
using SpaceSnoop.Wpf.Bootstrap.Storage;
using SpaceSnoop.Wpf.ViewModels.Sync;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
public class SyncLogTailTests
{
    private static readonly DateTimeOffset Stamp = new(2026, 8, 4, 19, 32, 5, TimeSpan.Zero);
    private string _dir = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _dir = Path.Combine(Path.GetTempPath(), "SpaceSnoop.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_dir, true);
    }

    [TestCase(SyncVerifyState.None, false, false, false, false)]
    [TestCase(SyncVerifyState.Completed, false, false, false, false)]
    [TestCase(SyncVerifyState.Completed, false, true, false, true)]
    [TestCase(SyncVerifyState.Completed, true, false, false, true)]
    [TestCase(SyncVerifyState.Interrupted, false, false, false, true)]
    [TestCase(SyncVerifyState.None, false, false, true, true)]
    public void Исход_читается_из_полей_JSON(
        SyncVerifyState verify, bool error, bool mismatch, bool cancelled, bool hasErrors)
    {
        const string name = "резерв\r\n\"]}: 0 ошибок, расхождений: 0";
        const string relativePath = "dir{0}/file}.txt";
        var report = new SyncReport { CopiedCount = 1 };
        report.AddApplied(SyncAction.CopyToRight, relativePath, 4);
        if (error)
        {
            report.Errors.Add(new(relativePath, SyncAction.CopyToRight, "Access denied"));
        }

        if (mismatch)
        {
            report.Mismatches.Add(new(relativePath, SyncAction.CopyToRight, "Different content"));
        }

        if (cancelled)
        {
            report.MarkCancelled();
        }

        var path = Path.Combine(_dir, "sync-log.jsonl");
        SyncLog.Append(path, SyncLogOrigin.Scheduled, name, report, verify, Stamp);

        using var entry = JsonDocument.Parse(File.ReadLines(path).Single());
        var run = SyncLog.ReadTail(_dir, SyncLogOrigin.Scheduled, 1).Single();

        Assert.Multiple(() =>
        {
            Assert.That(entry.RootElement.GetProperty("version").GetInt32(), Is.EqualTo(1));
            Assert.That(entry.RootElement.GetProperty("applied")[0].GetProperty("relativePath").GetString(), Is.EqualTo(relativePath));
            Assert.That(run, Is.EqualTo(new SyncLogRun(Stamp, SyncLogOrigin.Scheduled, name, 1,
                report.Errors.Count, report.Mismatches.Count, verify, cancelled)));
            Assert.That(run.HasErrors, Is.EqualTo(hasErrors));
        });
    }

    [Test]
    public void История_читает_старые_и_новые_запуски_расписания_через_ротацию()
    {
        File.WriteAllLines(Path.Combine(_dir, "sync-log.txt"),
        [
            "[2026-08-03 19:32:05] Автосинхронизация [старый]: 1 успешно, 0 ошибок",
            "  деталь",
            "[2026-08-03 19:32:06] Синхронизация (запуск агентом через MCP): 1 успешно, 0 ошибок",
        ]);
        File.WriteAllLines(Path.Combine(_dir, "sync-log_001.txt"),
        [
            "[2026-08-03 19:32:07] Автосинхронизация [профиль: 5 успешно, 0 ошибок]: 1 успешно, 1 ошибок, расхождений: 1 234",
        ]);
        File.WriteAllText(Path.Combine(_dir, "winforms-sync-log.txt"),
            "[2026-08-03 19:32:08] Автосинхронизация [legacy]: 9 успешно, 0 ошибок");
        var report = new SyncReport();
        var path = Path.Combine(_dir, "sync-log.jsonl");
        SyncLog.Append(path, SyncLogOrigin.Scheduled, "новый", report, SyncVerifyState.None, Stamp);
        SyncLog.Append(path, SyncLogOrigin.Mcp, "Агент", report, SyncVerifyState.None, Stamp.AddMinutes(1));
        File.AppendAllText(path, "{\n{\"version\":2,\"run\":{\"origin\":1}}\n");
        SyncLog.Append(Path.Combine(_dir, "sync-log_001.jsonl"), SyncLogOrigin.Scheduled, "новейший",
            report, SyncVerifyState.None, Stamp.AddMinutes(2));

        var runs = SyncLog.ReadTail(_dir, SyncLogOrigin.Scheduled, 3);

        Assert.Multiple(() =>
        {
            Assert.That(runs.Select(run => run.Name), Is.EqualTo(new[] { "новейший", "новый", "профиль: 5 успешно, 0 ошибок" }));
            Assert.That(runs[2].ErrorCount, Is.EqualTo(1));
            Assert.That(runs[2].MismatchCount, Is.EqualTo(1234));
            Assert.That(runs[2].HasErrors, Is.True);
        });
    }
}
