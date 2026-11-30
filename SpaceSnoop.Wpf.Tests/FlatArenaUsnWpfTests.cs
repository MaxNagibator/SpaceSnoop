using KeepShell.Bootstrap;
using KeepShell.Testing;
using KeepShell.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol;
using SpaceSnoop.Core;
using SpaceSnoop.Core.Domain;
using SpaceSnoop.Core.Mft;
using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Bootstrap.Storage;
using SpaceSnoop.Wpf.Diagnostics;
using SpaceSnoop.Wpf.Mcp;
using SpaceSnoop.Wpf.ViewModels;
using SpaceSnoop.Wpf.ViewModels.Scan;
using SpaceSnoop.Wpf.Views;
using System.Runtime.CompilerServices;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class FlatArenaUsnWpfTests
{
    private string _directory = null!;
    private ServiceProvider _services = null!;
    private KeepShellLogging _logging = null!;
    private VisualTestHost _host = null!;
    private BindingErrorSink _sink = null!;
    private MainWindow _window = null!;
    private ScanViewModel _scan = null!;
    private ScanNodeFactory _factory = null!;
    private ToastHostViewModel _toasts = null!;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        _ = TestApplication.Ensure(AppResources.Sources);
        _directory = Path.Combine(Path.GetTempPath(), "SpaceSnoopFlatArenaUsn", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        ISettingsStore settings = new MemorySettings();
        settings.SetBool(SettingsKeys.UpdateCheckOnStartup, false);
        settings.SetBool(SettingsKeys.WelcomePending, false);
        settings.SetValue(SettingsKeys.EnableToastNotifications, "true");

        AppThemes.Register();
        ThemeManager.Apply(AppThemes.LightKey);
        ViewLocator.InstallIntoApplication();

        _logging = KeepShellLogging.Bootstrap(
            new()
            {
                LogsDirectory = Path.Combine(_directory, "logs"),
                FileNamePrefix = AppInfo.LogFilePrefix,
            });

        _services = App.ConfigureServices(settings, _logging);
        _scan = _services.GetRequiredService<ScanViewModel>();
        _factory = _services.GetRequiredService<ScanNodeFactory>();
        _toasts = _services.GetRequiredService<ToastHostViewModel>();
        _window = _services.GetRequiredService<MainWindow>();
        _window.Width = 1280;
        _window.Height = 800;
        _host = VisualTestHost.Show(_window);
        _ = _services.GetRequiredService<ShellViewModel>().TryNavigate(SectionKey.Scan);
        _host.Settle();
        _sink = BindingErrorSink.Attach();
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        _sink?.Dispose();
        _host?.Dispose();
        _services?.Dispose();
        _logging?.Dispose();

        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    [SetUp]
    public void SetUp()
    {
        _scan.Roots.Clear();
        _scan.SelectSingle(null);
        _factory.Visibility.Clear();
        _scan.Marks.RecountMarked();
        _toasts.Toasts.Clear();
        _scan.HasResult = true;
        _scan.IsPickerOpen = false;
        _scan.SelectedViewIndex = 0;
        _scan.Preferences.ReturnMemoryAfterScan = false;
        _host.Settle();
        _sink.Clear();
    }

    [Test]
    public void Аренные_пометки_обходят_дерево_без_материализации_фасадов_и_снимаются_рекурсивно()
    {
        var (store, root, _) = BuildFlatArena(Path.Combine(_directory, Guid.NewGuid().ToString("N")), nestedFileDeleted: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(store.MaterializedDirectoryFacadeCount, Is.EqualTo(1));
            Assert.That(ScanTreeEditor.HasMarkedSelfOrChild(root), Is.True);
            Assert.That(store.MaterializedDirectoryFacadeCount, Is.EqualTo(1));
        }

        ScanNodeViewModel.RestoreRecursive(root);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(store.MaterializedDirectoryFacadeCount, Is.EqualTo(1));
            Assert.That(ScanTreeEditor.HasMarkedSelfOrChild(root), Is.False);
        }

        var (markedStore, markedRoot, _) = BuildFlatArena(Path.Combine(_directory, Guid.NewGuid().ToString("N")), nestedFileDeleted: true);
        var rootNode = _factory.CreateRoot(markedRoot, new());
        _factory.MarksPresent = true;
        var countAfterRootNode = markedStore.MaterializedDirectoryFacadeCount;

        using (Assert.EnterMultipleScope())
        {
            Assert.That(countAfterRootNode, Is.LessThan(4));
            Assert.That(rootNode.CanMarkContentsDeleted, Is.True);
            Assert.That(rootNode.CanUnmarkContents, Is.True);
            Assert.That(markedStore.MaterializedDirectoryFacadeCount, Is.EqualTo(countAfterRootNode));
        }

        var collected = ScanTreeEditor.CollectMarked(markedRoot);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(collected, Has.Count.EqualTo(1));
            Assert.That(collected[0].Name, Is.EqualTo("deep.bin"));
            Assert.That(collected[0].TotalSize, Is.EqualTo(64));
        }

        ScanNodeViewModel.RestoreRecursive(markedRoot);
        Assert.That(rootNode.CanUnmarkContents, Is.False);

        GC.KeepAlive(store);
        GC.KeepAlive(markedStore);
    }

    [Test]
    public void Пакетная_пометка_и_откат_работают_на_плоской_арене_после_сборки_мусора()
    {
        var (storeWeak, rootWeak, branchFileWeak, undo) = CreateFlatArenaAndMarkBranch(useApplyScanResult: false);

        ForceFullGc();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(storeWeak.TryGetTarget(out _), Is.True);
            Assert.That(rootWeak.TryGetTarget(out _), Is.True);
            Assert.That(branchFileWeak.TryGetTarget(out _), Is.True);
            Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(1));
            Assert.That(CountUndoPins(rootWeak), Is.EqualTo(1));
        }

        ExecuteUndoOnFlatArena(undo, rootWeak);
        Assert.That(_sink.Errors, Is.Empty, () => string.Join(Environment.NewLine, _sink.Errors));
        GC.KeepAlive(undo);
    }

    [Test]
    public void Освобождение_корня_на_плоской_арене_позволяет_собрать_корень_и_ScanTreeStore()
    {
        var (storeWeakA, rootWeakA, _, undoA) = CreateFlatArenaAndMarkBranch(useApplyScanResult: true);
        DropRootsAndSelection();
        ForceFullGc();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootWeakA.TryGetTarget(out _), Is.False);
            Assert.That(storeWeakA.TryGetTarget(out _), Is.False);
        }

        GC.KeepAlive(undoA);

        var (storeWeakB, rootWeakB, _, undoB) = CreateFlatArenaAndMarkBranch(useApplyScanResult: false);
        ExecuteUndoOnFlatArena(undoB, rootWeakB);
        DropRootsAndSelection();
        ForceFullGc();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootWeakB.TryGetTarget(out _), Is.False);
            Assert.That(storeWeakB.TryGetTarget(out _), Is.False);
            Assert.That(_sink.Errors, Is.Empty, () => string.Join(Environment.NewLine, _sink.Errors));
        }

        GC.KeepAlive(undoB);
    }

    [Test]
    public void TransferMarks_на_том_же_экземпляре_корня_сохраняет_пометки_USN_обновления()
    {
        var (store, fresh, branchIdx, nestedIdx) = BuildFlatArenaWithIndices(Path.Combine(_directory, Guid.NewGuid().ToString("N")));

        MarkDirectoryAndNestedFileInHelper(store, branchIdx, nestedIdx);
        var previousRoot = _factory.CreateRoot(fresh, new());

        var (transferred, lost) = ScanTreeEditor.TransferMarks([previousRoot], fresh, marksPresent: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lost, Is.Zero);
            Assert.That(transferred, Has.Count.EqualTo(1));
            Assert.That(transferred[0].Name, Is.EqualTo("branch"));
            Assert.That(transferred[0].IsDeleted, Is.True);
        }

        ScanNodeViewModel.RestoreRecursive(fresh);
        fresh.Delete();

        var (rootTransferred, rootLost) = ScanTreeEditor.TransferMarks([previousRoot, previousRoot], fresh, marksPresent: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rootLost, Is.Zero);
            Assert.That(rootTransferred, Is.EqualTo(new SpaceBase[] { fresh }));
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void TransferMarks_учитывает_UsnLostMarks_при_внешнем_удалении_помеченного_файла_на_том_же_корне()
    {
        var (store, fresh, branchIdx, nestedIdx) = BuildFlatArenaWithIndices(Path.Combine(_directory, Guid.NewGuid().ToString("N")));
        MarkNestedFileInHelper(store, nestedIdx);
        var previousRoot = _factory.CreateRoot(fresh, new());

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 64, SizeKnown = true };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = 0;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = branchIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = nestedIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~nestedIdx;
        capture.FrnNameId[22] = store.GetDirectoryRef(nestedIdx).FileCount > 0
            ? fresh.SubDirectories.Single(static d => d.Name == "branch").SubDirectories.Single().FileEntries[0].NameId
            : 0;
        capture.FrnSequence[22] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var source = new SingleDeleteUsnSource(deleteFrn: (1UL << MftLayout.ReferenceMaskBits) | 22u, journalNextUsn: 200);

        var ok = usnIndex.TryRefresh(source, out var summary, CancellationToken.None);
        Assert.That(ok, Is.True);
        Assert.That(summary.RemovedMarkedCount, Is.EqualTo(1));

        var (transferred, lost) = ScanTreeEditor.TransferMarks([previousRoot], fresh, marksPresent: true, summary.RemovedMarkedCount);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(lost, Is.EqualTo(1));
            Assert.That(transferred, Is.Empty);
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void ApplyScanResult_соседняя_папка_после_USN_удаления_не_поглощает_уведомление_о_потерянной_пометке()
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var (store, root, branchIdx, nestedIdx) = BuildFlatArenaWithIndices(caseDir);
        var other = root.SubDirectories.Single(static d => d.Name == "other");
        var otherIdx = other.DirIndex;

        MarkNestedFileInHelper(store, nestedIdx);
        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true));
        _scan.Marks.RecountMarked();
        _toasts.Toasts.Clear();
        _host.Settle();

        Assert.That(_scan.Marks.HasMarked, Is.True);

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 64, SizeKnown = true };
        entries[23] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = 0;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = branchIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = nestedIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~nestedIdx;
        capture.FrnNameId[22] = root.SubDirectories.Single(static d => d.Name == "branch").SubDirectories.Single().FileEntries[0].NameId;
        capture.FrnSequence[22] = 1;
        capture.FrnLocation[23] = otherIdx;
        capture.FrnSequence[23] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var source = new SingleDeleteUsnSource(deleteFrn: (1UL << MftLayout.ReferenceMaskBits) | 22u, journalNextUsn: 200);

        Assert.That(usnIndex.TryRefresh(source, out var summary, CancellationToken.None), Is.True);
        Assert.That(summary.RemovedMarkedCount, Is.EqualTo(1));

        // Sibling scan must neither report nor consume the parent root's lost mark.
        var otherLost = usnIndex.ConsumeLostMarksForRoot(otherIdx);
        Assert.That(otherLost, Is.Zero);
        _scan.ApplyScanResult(other, TimeSpan.FromSeconds(1), null, new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: otherLost));
        _host.Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scan.Marks.HasMarked, Is.False);
            Assert.That(_toasts.Toasts.Any(static t => t.Message.Contains("Не перенесено пометок", StringComparison.Ordinal)), Is.False);
        }

        // Rescanning the original root must still notify even after Marks.HasMarked dropped to false.
        var rootLost = usnIndex.ConsumeLostMarksForRoot(0);
        Assert.That(rootLost, Is.EqualTo(1));
        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: rootLost));
        _host.Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                _toasts.Toasts.Any(static t => t.Message.Contains("Не перенесено пометок на удаление: 1", StringComparison.Ordinal)),
                Is.True);
            Assert.That(usnIndex.ConsumeLostMarksForRoot(0), Is.Zero);
            Assert.That(ScanTreeEditor.TransferMarks([], root, marksPresent: false, usnLostMarks: 1).Lost, Is.EqualTo(1));
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void ApplyScanResult_переход_к_копии_поддерева_USN_сохраняет_потерю_и_оставшуюся_пометку()
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var store = new ScanTreeStore(1);
        var writer = new FileSlabWriter(store);
        var rootIdx = store.AllocateDirectorySlot();
        var workIdx = store.AllocateDirectorySlot();
        var otherIdx = store.AllocateDirectorySlot();

        var lostNameId = store.Names.Intern("lost.bin");
        var keptNameId = store.Names.Intern("kept.bin");
        var sharedNameId = store.Names.Intern("shared.bin");

        writer.WriteFiles(
            [
                new FileEntry { Size = 64, NameId = lostNameId, State = SpaceState.Added },
                new FileEntry { Size = 128, NameId = keptNameId, State = SpaceState.Added },
            ],
            out var workStart);
        writer.WriteFiles(
            [new FileEntry { Size = 32, NameId = sharedNameId, State = SpaceState.Added }],
            out var otherStart);

        store.GetDirectoryRef(rootIdx) = new()
        {
            NameId = store.Names.Intern(caseDir),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            TotalSize = 224,
            TotalFileCount = 3,
            TotalDirCount = 2,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(workIdx) = new()
        {
            NameId = store.Names.Intern("work"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            FileStart = workStart,
            FileCount = 2,
            Size = 192,
            TotalSize = 192,
            TotalFileCount = 2,
            TotalDirCount = 0,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(otherIdx) = new()
        {
            NameId = store.Names.Intern("other"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            FileStart = otherStart,
            FileCount = 1,
            Size = 32,
            TotalSize = 32,
            TotalFileCount = 1,
            TotalDirCount = 0,
            State = SpaceState.Added,
        };
        store.LinkChildDirectory(rootIdx, workIdx);
        store.LinkChildDirectory(rootIdx, otherIdx);
        store.Freeze();

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1, Size = 64, SizeKnown = true };
        entries[23] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1, Size = 128, SizeKnown = true };
        entries[24] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 32, SizeKnown = true };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = rootIdx;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = workIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = otherIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~workIdx;
        capture.FrnNameId[22] = lostNameId;
        capture.FrnSequence[22] = 1;
        capture.FrnLocation[23] = ~workIdx;
        capture.FrnNameId[23] = keptNameId;
        capture.FrnSequence[23] = 1;
        capture.FrnLocation[24] = ~otherIdx;
        capture.FrnNameId[24] = sharedNameId;
        capture.FrnSequence[24] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var workDirInfo = new DirectoryInfo(Path.Combine(caseDir, "work"));

        // Initial scan opens work directly from the shared store and registers tracking for workIdx.
        var initialWork = usnIndex.ResolveSubtreeRoot(workIdx, workDirInfo, out _, out _);
        initialWork.FixAbsolutePath(workDirInfo);
        var initialLost = usnIndex.PeekLostMarksForRoot(workIdx, out var initialGen, out var initialWatermark);
        var initialReceipt = new MftUsnLostMarksReceipt(usnIndex, workIdx, initialGen, initialWatermark);
        _scan.ApplyScanResult(
            initialWork,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: initialLost, UsnLostMarksReceipt: initialReceipt));
        _scan.MarkForAutomation(initialWork.Files.ToArray<SpaceBase>(), mark: true);
        _toasts.Toasts.Clear();
        _host.Settle();

        Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(2));

        // USN deletes lost.bin and adds an external hardlink into work so the next scan returns a cloned subtree.
        var source = new ScriptedUsnSource(
            journalNextUsn: 200,
            events:
            [
                new MftUsnEvent((1UL << MftLayout.ReferenceMaskBits) | 22u, 0x8000_0200u),
                new MftUsnEvent((1UL << MftLayout.ReferenceMaskBits) | 24u, 0x8000_0000u),
            ],
            records: new Dictionary<int, MftUsnRecord>
            {
                [24] = new MftUsnRecord
                {
                    Exists = true,
                    Sequence = 1,
                    PrimaryParent = 21,
                    PrimaryParentSequence = 1,
                    PrimaryName = "shared.bin",
                    Size = 32,
                    SizeKnown = true,
                    TotalNameCount = 2,
                    Alternates = [new MftUsnNameEntry(20, 1, "alias.bin", 1)],
                },
            });

        Assert.That(usnIndex.TryRefresh(source, out var summary, CancellationToken.None), Is.True);
        Assert.That(summary.RemovedMarkedCount, Is.EqualTo(1));

        var clonedWork = usnIndex.ResolveSubtreeRoot(workIdx, workDirInfo, out _, out _);
        clonedWork.FixAbsolutePath(workDirInfo);
        Assert.That(clonedWork, Is.Not.SameAs(initialWork));

        var peekLost = usnIndex.PeekLostMarksForRoot(workIdx, out var peekGen, out var peekWatermark);
        var peekReceipt = new MftUsnLostMarksReceipt(usnIndex, workIdx, peekGen, peekWatermark);
        _scan.ApplyScanResult(
            clonedWork,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: peekLost, UsnLostMarksReceipt: peekReceipt));
        _host.Settle();

        var afterAckLost = usnIndex.PeekLostMarksForRoot(workIdx, out _, out _);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(peekLost, Is.EqualTo(1));
            Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(1));
            Assert.That(_scan.Marks.HasMarked, Is.True);
            Assert.That(
                _toasts.Toasts.Count(static t => t.Message.Contains("Не перенесено пометок на удаление: 1", StringComparison.Ordinal)),
                Is.EqualTo(1));
            Assert.That(afterAckLost, Is.Zero);
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void ApplyScanResult_два_параллельных_результата_USN_показывают_предупреждение_один_раз()
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var (store, root, branchIdx, nestedIdx) = BuildFlatArenaWithIndices(caseDir);
        MarkNestedFileInHelper(store, nestedIdx);
        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true));
        _scan.Marks.RecountMarked();
        _toasts.Toasts.Clear();
        _host.Settle();

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 64, SizeKnown = true };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = 0;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = branchIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = nestedIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~nestedIdx;
        capture.FrnNameId[22] = root.SubDirectories.Single(static d => d.Name == "branch").SubDirectories.Single().FileEntries[0].NameId;
        capture.FrnSequence[22] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var source = new SingleDeleteUsnSource(deleteFrn: (1UL << MftLayout.ReferenceMaskBits) | 22u, journalNextUsn: 200);
        Assert.That(usnIndex.TryRefresh(source, out _, CancellationToken.None), Is.True);

        var firstLost = usnIndex.PeekLostMarksForRoot(0, out var firstGen, out var firstWatermark);
        var secondLost = usnIndex.PeekLostMarksForRoot(0, out var secondGen, out var secondWatermark);
        var firstNotes = new ScanNotes(
            true,
            1,
            0,
            0,
            0,
            0,
            0,
            UsedUsn: true,
            UsnLostMarks: firstLost,
            UsnLostMarksReceipt: new(usnIndex, 0, firstGen, firstWatermark));
        var secondNotes = new ScanNotes(
            true,
            1,
            0,
            0,
            0,
            0,
            0,
            UsedUsn: true,
            UsnLostMarks: secondLost,
            UsnLostMarksReceipt: new(usnIndex, 0, secondGen, secondWatermark));

        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, firstNotes);
        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, secondNotes);
        _host.Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(firstLost, Is.EqualTo(1));
            Assert.That(secondLost, Is.EqualTo(1));
            Assert.That(
                _toasts.Toasts.Count(static t => t.Message.Contains("Не перенесено пометок на удаление:", StringComparison.Ordinal)),
                Is.EqualTo(1));
            Assert.That(usnIndex.PeekLostMarksForRoot(0, out _, out _), Is.Zero);
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void ApplyScanResult_обратный_переход_с_копии_на_общее_дерево_не_возвращает_снятую_пометку()
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var store = new ScanTreeStore(1);
        var writer = new FileSlabWriter(store);
        var rootIdx = store.AllocateDirectorySlot();
        var workIdx = store.AllocateDirectorySlot();
        var otherIdx = store.AllocateDirectorySlot();

        var goneNameId = store.Names.Intern("gone.bin");
        var keptNameId = store.Names.Intern("kept.bin");
        var liveNameId = store.Names.Intern("live.bin");
        var sharedNameId = store.Names.Intern("primary.bin");

        writer.WriteFiles(
            [
                new FileEntry { Size = 64, NameId = goneNameId, State = SpaceState.Added },
                new FileEntry { Size = 128, NameId = keptNameId, State = SpaceState.Added },
                new FileEntry { Size = 256, NameId = liveNameId, State = SpaceState.Added },
            ],
            out var workStart);
        writer.WriteFiles(
            [new FileEntry { Size = 32, NameId = sharedNameId, State = SpaceState.Added }],
            out var otherStart);

        store.GetDirectoryRef(rootIdx) = new()
        {
            NameId = store.Names.Intern(caseDir),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            TotalSize = 480,
            TotalFileCount = 4,
            TotalDirCount = 2,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(workIdx) = new()
        {
            NameId = store.Names.Intern("work"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            FileStart = workStart,
            FileCount = 3,
            Size = 448,
            TotalSize = 448,
            TotalFileCount = 3,
            TotalDirCount = 0,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(otherIdx) = new()
        {
            NameId = store.Names.Intern("other"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            FileStart = otherStart,
            FileCount = 1,
            Size = 32,
            TotalSize = 32,
            TotalFileCount = 1,
            TotalDirCount = 0,
            State = SpaceState.Added,
        };
        store.LinkChildDirectory(rootIdx, workIdx);
        store.LinkChildDirectory(rootIdx, otherIdx);
        store.Freeze();

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1, Size = 64, SizeKnown = true };
        entries[23] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1, Size = 128, SizeKnown = true };
        entries[24] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1, Size = 256, SizeKnown = true };
        entries[25] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 32, SizeKnown = true };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = rootIdx;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = workIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = otherIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~workIdx;
        capture.FrnNameId[22] = goneNameId;
        capture.FrnSequence[22] = 1;
        capture.FrnLocation[23] = ~workIdx;
        capture.FrnNameId[23] = keptNameId;
        capture.FrnSequence[23] = 1;
        capture.FrnLocation[24] = ~workIdx;
        capture.FrnNameId[24] = liveNameId;
        capture.FrnSequence[24] = 1;
        capture.FrnLocation[25] = ~otherIdx;
        capture.FrnNameId[25] = sharedNameId;
        capture.FrnSequence[25] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var workDirInfo = new DirectoryInfo(Path.Combine(caseDir, "work"));

        var initialWork = usnIndex.ResolveSubtreeRoot(workIdx, workDirInfo, out _, out _);
        initialWork.FixAbsolutePath(workDirInfo);
        var initLost = usnIndex.PeekLostMarksForRoot(workIdx, out var initGen, out var initWatermark);
        _scan.ApplyScanResult(
            initialWork,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: initLost, UsnLostMarksReceipt: new(usnIndex, workIdx, initGen, initWatermark)));
        _scan.MarkForAutomation(
            [
                initialWork.Files.Single(static f => f.Name == "gone.bin"),
                initialWork.Files.Single(static f => f.Name == "kept.bin"),
            ],
            mark: true);
        _toasts.Toasts.Clear();
        _host.Settle();

        // Transition shared -> clone while deleting gone.bin and adding alias.bin.
        var addLinkSource = new ScriptedUsnSource(
            journalNextUsn: 200,
            events:
            [
                new MftUsnEvent((1UL << MftLayout.ReferenceMaskBits) | 22u, 0x8000_0200u),
                new MftUsnEvent((1UL << MftLayout.ReferenceMaskBits) | 25u, 0x8000_0000u),
            ],
            records: new Dictionary<int, MftUsnRecord>
            {
                [25] = new MftUsnRecord
                {
                    Exists = true,
                    Sequence = 1,
                    PrimaryParent = 21,
                    PrimaryParentSequence = 1,
                    PrimaryName = "primary.bin",
                    Size = 32,
                    SizeKnown = true,
                    TotalNameCount = 2,
                    Alternates = [new MftUsnNameEntry(20, 1, "alias.bin", 1)],
                },
            });
        Assert.That(usnIndex.TryRefresh(addLinkSource, out _, CancellationToken.None), Is.True);

        var clonedWork = usnIndex.ResolveSubtreeRoot(workIdx, workDirInfo, out _, out _);
        clonedWork.FixAbsolutePath(workDirInfo);
        var cloneLost = usnIndex.PeekLostMarksForRoot(workIdx, out var cloneGen, out var cloneWatermark);
        _scan.ApplyScanResult(
            clonedWork,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: cloneLost, UsnLostMarksReceipt: new(usnIndex, workIdx, cloneGen, cloneWatermark)));
        _host.Settle();

        // Unmark kept.bin and mark live.bin + alias.bin inside the clone.
        _scan.MarkForAutomation([clonedWork.Files.Single(static f => f.Name == "kept.bin")], mark: false);
        _scan.MarkForAutomation(
            [
                clonedWork.Files.Single(static f => f.Name == "live.bin"),
                clonedWork.Files.Single(static f => f.Name == "alias.bin"),
            ],
            mark: true);
        _toasts.Toasts.Clear();
        _host.Settle();

        // Remove the external hardlink so the next scan switches back to the shared Store facade.
        var removeLinkSource = new ScriptedUsnSource(
            journalNextUsn: 300,
            events: [new MftUsnEvent((1UL << MftLayout.ReferenceMaskBits) | 25u, 0x8000_0000u)],
            records: new Dictionary<int, MftUsnRecord>
            {
                [25] = new MftUsnRecord
                {
                    Exists = true,
                    Sequence = 1,
                    PrimaryParent = 21,
                    PrimaryParentSequence = 1,
                    PrimaryName = "primary.bin",
                    Size = 32,
                    SizeKnown = true,
                    TotalNameCount = 1,
                },
            });
        Assert.That(usnIndex.TryRefresh(removeLinkSource, out _, CancellationToken.None), Is.True);

        var backWork = usnIndex.ResolveSubtreeRoot(workIdx, workDirInfo, out _, out _);
        backWork.FixAbsolutePath(workDirInfo);
        Assert.That(backWork, Is.SameAs(initialWork));

        var backLost = usnIndex.PeekLostMarksForRoot(workIdx, out var backGen, out var backWatermark);
        _scan.ApplyScanResult(
            backWork,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: backLost, UsnLostMarksReceipt: new(usnIndex, workIdx, backGen, backWatermark)));
        _host.Settle();

        var deletionQueue = ScanTreeEditor.CollectMarked(_scan.Roots);

        // Also verify direct TransferMarks clears stale shared marks even when marksPresent == false.
        backWork.Files.Single(static f => f.Name == "kept.bin").Delete();
        clonedWork.RestoreRecursive();
        var cloneNode = _factory.CreateRoot(clonedWork, new());
        var emptyTransfer = ScanTreeEditor.TransferMarks(
            [cloneNode],
            backWork,
            marksPresent: false,
            usnLostMarks: 0,
            new(usnIndex, workIdx, backGen, backWatermark));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(1));
            Assert.That(deletionQueue.Select(static item => item.Name).ToArray(), Is.EqualTo(new[] { "live.bin" }));
            Assert.That(
                _toasts.Toasts.Count(static t => t.Message.Contains("Не перенесено пометок на удаление: 1", StringComparison.Ordinal)),
                Is.EqualTo(1));
            Assert.That(emptyTransfer.Transferred, Is.Empty);
            Assert.That(backWork.Files.Single(static f => f.Name == "kept.bin").IsDeleted, Is.False);
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void ApplyScanResult_вытеснение_USN_кэша_до_показа_сохраняет_предупреждение_без_повтора()
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var (store, root, firstNotes, secondNotes, indexWeak) = CaptureEvictedUsnNotes(caseDir);
        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true));
        _toasts.Toasts.Clear();
        _host.Settle();

        ForceFullGc();

        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, firstNotes);
        _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, secondNotes);
        _host.Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(indexWeak.TryGetTarget(out _), Is.False);
            Assert.That(
                _toasts.Toasts.Count(static t => t.Message.Contains("Не перенесено пометок на удаление: 1", StringComparison.Ordinal)),
                Is.EqualTo(1));
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void Mcp_scan_directory_без_показа_не_поглощает_потерянную_пометку_USN_того_же_корня()
    {
        var volumeRoot = Path.GetPathRoot(_directory)!;
        var letter = char.ToUpperInvariant(volumeRoot[0]);
        var (store, root, branchIdx, nestedIdx) = BuildFlatArenaWithIndices(volumeRoot);
        var otherIdx = root.SubDirectories.Single(static x => x.Name == "other").DirIndex;

        MarkNestedFileInHelper(store, nestedIdx);

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 64, SizeKnown = true };
        entries[23] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = 0;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = branchIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = nestedIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~nestedIdx;
        capture.FrnNameId[22] = root.SubDirectories.Single(static x => x.Name == "branch").SubDirectories.Single().FileEntries[0].NameId;
        capture.FrnSequence[22] = 1;
        capture.FrnLocation[23] = otherIdx;
        capture.FrnSequence[23] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var source = new SingleDeleteUsnSource(deleteFrn: (1UL << MftLayout.ReferenceMaskBits) | 22u, journalNextUsn: 200);
        var mftScanner = new MftScanner(
            null,
            (char _, out IMftUsnSource? opened, out MftUsnErrorKind error, out int win32) =>
            {
                opened = source;
                error = MftUsnErrorKind.None;
                win32 = 0;
                return true;
            });
        var baseResult = new MftScanResult(root, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, string.Empty);
        mftScanner.CacheUsnSession(letter, usnIndex, baseResult);

        var settings = new MemorySettings();
        settings.SetValue(SettingsKeys.ScanMftEnabled, "true");
        settings.SetValue(SettingsKeys.ScanMftRootOnly, "false");
        var scanPreferences = new ScanPreferences(settings);
        var runner = new ScanRunner(new(), mftScanner, scanPreferences, NullLogger<ScanRunner>.Instance);

        var applied = new List<(DirectorySpace Root, ScanNotes Notes)>();
        var scanDouble = new ScanAutomationDouble
        {
            OnApply = (appliedRoot, appliedNotes) =>
            {
                applied.Add((appliedRoot, appliedNotes));

                if (appliedNotes.UsedUsn)
                {
                    ScanRunner.AcknowledgeUsnResult(appliedNotes);
                }
            },
        };
        using var monitor = TestDiagnostics.Monitor();
        var operations = new PerformanceOperations(monitor);
        using var networkDrives = new NetworkDriveRestore();
        var bridge = new McpBridge(
            settings,
            new SyncAutomationDouble(),
            scanDouble,
            new(settings),
            scanPreferences,
            runner,
            new(),
            new(),
            new(),
            new CleanupAutomationDouble(),
            new(new(), new(settings)),
            monitor,
            operations,
            new(NullLogger<DirectoryComparer>.Instance),
            new FakeAppNavigator(),
            networkDrives,
            NullLogger<McpBridge>.Instance);

        VisualTestHost.Run(async () =>
        {
            // Background scan_directory(show=false) on the same root must not consume the pending lost mark.
            _ = await bridge.Scan.ScanAsync(volumeRoot, 2, 20, show: false, CancellationToken.None);
            Assert.That(applied, Is.Empty);

            // A show=true scan rejected as busy after traversal must not consume the pending lost mark either.
            var scanChecks = 0;
            scanDouble.ScanningProbe = () => ++scanChecks == 2;
            _ = await Assert.ThrowsAsync<McpException>(() => bridge.Scan.ScanAsync(volumeRoot, 2, 20, show: true, CancellationToken.None));
            Assert.That(applied, Is.Empty);
            scanDouble.ScanningProbe = static () => false;

            // Next window scan_directory(show=true) receives UsnLostMarks=1 and acknowledges it on ApplyScanResult.
            _ = await bridge.Scan.ScanAsync(volumeRoot, 2, 20, show: true, CancellationToken.None);
            _ = await bridge.Scan.ScanAsync(volumeRoot, 2, 20, show: true, CancellationToken.None);
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(applied, Has.Count.EqualTo(2));
            Assert.That(applied[0].Notes.UsedUsn, Is.True);
            Assert.That(applied[0].Notes.UsnLostMarks, Is.EqualTo(1));
            Assert.That(applied[1].Notes.UsedUsn, Is.True);
            Assert.That(applied[1].Notes.UsnLostMarks, Is.Zero);
        }

        GC.KeepAlive(store);
    }

    [Test]
    public async Task ScanNotes_пробрасывает_UsedUsn_а_USN_обновление_не_планирует_Gen2_сборку()
    {
        var runner = new ScanRunner(new(), new(), new(new MemorySettings()), NullLogger<ScanRunner>.Instance);
        var traversalNotes = ScanNotes.ForTraversal(2);
        var mftNotes = new ScanNotes(true, 4, 0, 0, 0, 0, 0);
        var usnNotes = new ScanNotes(true, 4, 0, 0, 0, 0, 0, UsedUsn: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(traversalNotes.UsedUsn, Is.False);
            Assert.That(mftNotes.UsedUsn, Is.False);
            Assert.That(usnNotes.UsedUsn, Is.True);
            Assert.That(runner.HasUsnCacheFor(_directory), Is.False);
            Assert.That(runner.HasUsnCacheFor(@"\\server\share\dir"), Is.False);
        }

        runner.InvalidateUsnCache(_directory);
        runner.InvalidateUsnCache();

        var large = new DirectorySpace(Path.Combine(_directory, "large"), null, DateTime.Today, DateTime.Today);
        large.SetAggregatedTotals(1_000_000, (int)AppDefaults.ScanMemoryReturnMinNodes, 1);

        var usnTask = _scan.ScheduleReturnScanMemory(large, usedMft: true, usedUsn: true);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(usnTask.IsCompleted, Is.True);
            Assert.That(await usnTask, Is.EqualTo(ScanMemoryReturnOutcome.Skipped));
        }

        var fullMftTask = _scan.ScheduleReturnScanMemory(large, usedMft: true, usedUsn: false);
        Assert.That(fullMftTask.IsCompleted, Is.False);
        _scan.ApplyScanResult(BuildFlatArena(Path.Combine(_directory, "cancel")).Root, TimeSpan.FromSeconds(1), null, usnNotes);
        Assert.That(await fullMftTask.WaitAsync(TimeSpan.FromSeconds(5)), Is.EqualTo(ScanMemoryReturnOutcome.Cancelled));
    }

    [Test]
    public void Открытая_подпапка_не_воскрешает_пометку_вне_себя_при_USN_и_возврате_к_общему_дереву()
    {
        var harness = new UsnScenarioHarness(Path.Combine(_directory, Guid.NewGuid().ToString("N")));
        var initial = harness.ScanSub();
        ShowUsnResult(initial);
        ShowUsnResult(harness.ScanChild());

        _scan.MarkForAutomation([initial.Root.Files.Single(static f => f.Name == "kept.bin")], mark: true);
        _host.Settle();

        harness.AddAlias();
        var clone = harness.ScanSub();
        Assert.That(ReferenceEquals(initial.Root.Store, clone.Root.Store), Is.False);
        ShowUsnResult(clone);

        _scan.MarkForAutomation([clone.Root.Files.Single(static f => f.Name == "kept.bin")], mark: false);
        _scan.MarkForAutomation([clone.Root.Files.Single(static f => f.Name == "live.bin")], mark: true);
        _host.Settle();

        harness.RemoveAlias();
        var back = harness.ScanSub();
        Assert.That(back.Root, Is.SameAs(initial.Root));
        ShowUsnResult(back);

        var queue = ScanTreeEditor.CollectMarked(_scan.Roots).Select(static x => x.Name).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(1));
            Assert.That(queue, Is.EqualTo(new[] { "live.bin" }));
            Assert.That(initial.Root.Files.Single(static f => f.Name == "kept.bin").IsDeleted, Is.False);
        }
    }

    [Test]
    public void Освобождение_копии_при_открытой_подпапке_не_воскрешает_внешние_пометки_и_сохраняет_внутренние()
    {
        var harness = new UsnScenarioHarness(Path.Combine(_directory, Guid.NewGuid().ToString("N")));
        var initial = harness.ScanSub();
        var child = harness.ScanChild();
        ShowUsnResult(initial);
        ShowUsnResult(child);

        _scan.MarkForAutomation([initial.Root.Files.Single(static f => f.Name == "kept.bin")], mark: true);
        _host.Settle();

        harness.AddAlias();
        var clone = harness.ScanSub();
        ShowUsnResult(clone);

        _scan.MarkForAutomation([clone.Root.Files.Single(static f => f.Name == "kept.bin")], mark: false);
        _host.Settle();

        _scan.Preferences.ReleaseBeforeRescan = true;
        ((IScanAutomation)_scan).ReleaseBeforeScan(harness.SubPath);
        _host.Settle();

        harness.RemoveAlias();
        var back = harness.ScanSub();
        ShowUsnResult(back);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(_scan.Marks.MarkedCount, Is.Zero);
            Assert.That(ScanTreeEditor.CollectMarked(_scan.Roots), Is.Empty);
            Assert.That(back.Root.Files.Single(static f => f.Name == "kept.bin").IsDeleted, Is.False);
        }

        _scan.MarkForAutomation([child.Root.Files.Single(static f => f.Name == "inner.bin")], mark: true);
        ScanTreeEditor.RemoveRoot(_scan.Roots, harness.SubPath);
        initial.Root.Files.Single(static f => f.Name == "kept.bin").Delete();
        _host.Settle();

        var reopened = harness.ScanSub();
        ShowUsnResult(reopened);

        var remainingMarkedNames = ScanTreeEditor.CollectMarked(_scan.Roots).Select(static x => x.Name).Distinct().ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(reopened.Root.Files.Single(static f => f.Name == "kept.bin").IsDeleted, Is.False);
            Assert.That(child.Root.Files.Single(static f => f.Name == "inner.bin").IsDeleted, Is.True);
            Assert.That(remainingMarkedNames, Is.EqualTo(new[] { "inner.bin" }));
        }
    }

    [TestCase(true, false)]
    [TestCase(true, true)]
    public void Новый_файл_на_том_же_пути_с_другим_FRN_не_наследует_пометку_копии(bool clonedBefore, bool clonedAfter)
    {
        var harness = new UsnScenarioHarness(Path.Combine(_directory, Guid.NewGuid().ToString("N")));

        if (clonedBefore)
        {
            harness.AddAlias();
        }

        var initial = harness.ScanSub();
        ShowUsnResult(initial);
        _scan.MarkForAutomation([initial.Root.Files.Single(static f => f.Name == "gone.bin")], mark: true);
        _toasts.Toasts.Clear();
        _host.Settle();

        if (clonedBefore != clonedAfter)
        {
            if (clonedAfter)
            {
                harness.AddAlias();
            }
            else
            {
                harness.RemoveAlias();
            }
        }

        harness.ReplaceGoneAtSamePath();
        var fresh = harness.ScanSub();
        ShowUsnResult(fresh);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(fresh.Root, Is.Not.SameAs(initial.Root));
            Assert.That(fresh.Root.Files.Single(static f => f.Name == "gone.bin").Size, Is.EqualTo(990));
            Assert.That(fresh.Root.Files.Single(static f => f.Name == "gone.bin").IsDeleted, Is.False);
            Assert.That(_scan.Marks.MarkedCount, Is.Zero);
            Assert.That(ScanTreeEditor.CollectMarked(_scan.Roots), Is.Empty);
            Assert.That(
                _toasts.Toasts.Count(static t => t.Message.Contains("Не перенесено пометок на удаление: 1", StringComparison.Ordinal)),
                Is.EqualTo(1));
        }
    }

    [TestCase("before-receipt")]
    [TestCase("discard-before-eviction")]
    [TestCase("journal-reset")]
    [TestCase("after-receipt")]
    public void Потеря_пометки_USN_сохраняется_при_вытеснении_кэша_и_сбросе_журнала(string phase)
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var (store, initialRoot, indexWeak) = CreateEvictionScenarioAndShow(caseDir);
        _scan.MarkForAutomation([initialRoot.Files.Single(static f => f.Name == "gone.bin")], mark: true);
        _toasts.Toasts.Clear();
        _host.Settle();

        var (afterBackgroundUsedUsn, captured) = RunEvictionPhaseAndCapture(phase, initialRoot, indexWeak);
        ForceFullGc();

        var finalNotes = captured ?? new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: false, UsnLostMarks: 0);
        var finalRoot = captured is not null ? initialRoot : UsnScenarioHarness.BuildColdSub(caseDir);

        _scan.ApplyScanResult(finalRoot, TimeSpan.FromSeconds(1), null, finalNotes);
        _host.Settle();
        var afterFirstApplyLost = _scan.LastScanNotes.UsnLostMarks;

        if (captured is not null)
        {
            _scan.ApplyScanResult(finalRoot, TimeSpan.FromSeconds(1), null, finalNotes);
            _host.Settle();
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(afterBackgroundUsedUsn, Is.True);
            Assert.That(indexWeak.TryGetTarget(out _), Is.False);
            Assert.That(afterFirstApplyLost, Is.EqualTo(1));
            Assert.That(
                _toasts.Toasts.Count(static t => t.Message.Contains("Не перенесено пометок на удаление: 1", StringComparison.Ordinal)),
                Is.EqualTo(1));
            Assert.That(_scan.LastScanNotes.UsnLostMarks, Is.EqualTo(captured is not null ? 0 : 1));
        }

        GC.KeepAlive(store);
    }

    [Test]
    public void Поздняя_публикация_устаревшей_копии_не_перезаписывает_более_новый_результат()
    {
        var harness = new UsnScenarioHarness(Path.Combine(_directory, Guid.NewGuid().ToString("N")));
        harness.AddAlias();

        var older = harness.ScanSub();
        harness.DeleteGone();
        var newer = harness.ScanSub();

        ShowUsnResult(newer);
        var expectedNotes = _scan.LastScanNotes;
        _toasts.Toasts.Clear();
        _host.Settle();

        ShowUsnResult(older);

        var displayedFiles = ((DirectorySpace)_scan.Roots[0].Space!).Files.Select(static f => f.Name).Order(StringComparer.Ordinal).ToArray();
        var mcpApplied = ((IScanAutomation)_scan).TryApplyScanResult(
            older.Root,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true, UsnLostMarks: older.LostMarks, UsnLostMarksReceipt: older.Receipt),
            null);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(ReferenceEquals(older.Root.Store, newer.Root.Store), Is.False);
            Assert.That(_scan.Roots[0].Space, Is.SameAs(newer.Root));
            Assert.That(displayedFiles, Is.EqualTo(new[] { "alias.bin", "kept.bin", "live.bin" }));
            Assert.That(_scan.LastScanNotes, Is.EqualTo(expectedNotes));
            Assert.That(_toasts.Toasts, Is.Empty);
            Assert.That(mcpApplied, Is.False);
        }
    }

    [Test]
    public void Перенос_помеченной_подпапки_в_двух_дельтах_не_даёт_ложного_предупреждения_в_WPF()
    {
        var harness = new UsnScenarioHarness(Path.Combine(_directory, Guid.NewGuid().ToString("N")));
        var before = harness.ScanRoot();
        ShowUsnResult(before);

        var inner = before.Root.SubDirectories.Single(static d => d.Name == "Sub")
            .SubDirectories.Single(static d => d.Name == "Child")
            .Files.Single(static f => f.Name == "inner.bin");
        _scan.MarkForAutomation([inner], mark: true);
        _toasts.Toasts.Clear();
        _host.Settle();

        harness.ObserveParentAlreadyGone();
        _ = harness.ScanRoot(MftUsnLostMarksMode.None);

        harness.MoveChildAndDeleteOldParent();
        var after = harness.ScanRoot();
        ShowUsnResult(after);

        var queue = ScanTreeEditor.CollectMarked(_scan.Roots).Select(static item => item.AbsolutePath).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(after.LostMarks, Is.Zero);
            Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(1));
            Assert.That(queue, Is.EqualTo(new[] { Path.Combine(harness.RootPath, "Other", "Child", "inner.bin") }));
            Assert.That(
                _toasts.Toasts.Any(static t => t.Message.Contains("Не перенесено пометок на удаление:", StringComparison.Ordinal)),
                Is.False);
        }
    }

    private void ShowUsnResult(UsnScenarioResult result)
    {
        _scan.ApplyScanResult(
            result.Root,
            TimeSpan.FromSeconds(1),
            null,
            new ScanNotes(
                true,
                1,
                0,
                0,
                0,
                0,
                0,
                UsedUsn: result.UsedUsn,
                UsnLostMarks: result.LostMarks,
                UsnLostMarksReceipt: result.Receipt),
            driveCapacity: null);
        _host.Settle();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private (
        ScanTreeStore Store,
        DirectorySpace InitialRoot,
        WeakReference<MftUsnVolumeIndex> IndexWeak) CreateEvictionScenarioAndShow(string caseDir)
    {
        var harness = new UsnScenarioHarness(caseDir);
        var initial = harness.ScanSub();
        ShowUsnResult(initial);
        return (initial.Root.Store!, initial.Root, new(harness.Index));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (bool UsedUsn, ScanNotes? CapturedNotes) RunEvictionPhaseAndCapture(
        string phase,
        DirectorySpace initialRoot,
        WeakReference<MftUsnVolumeIndex> indexWeak)
    {
        if (!indexWeak.TryGetTarget(out var index))
        {
            return (false, null);
        }

        var source = new SingleDeleteUsnSource(deleteFrn: (1UL << MftLayout.ReferenceMaskBits) | 31u, journalNextUsn: 200);
        var ok = index.TryRefresh(source, out _, CancellationToken.None);

        if (phase == "discard-before-eviction")
        {
            _ = index.PeekLostMarksForRoot(initialRoot.DirIndex, out _, out _);
            return (ok, null);
        }

        if (phase == "after-receipt")
        {
            var lost = index.PeekLostMarksForRoot(initialRoot.DirIndex, out var gen, out var watermark);
            var captured = new ScanNotes(
                true,
                1,
                0,
                0,
                0,
                0,
                0,
                UsedUsn: true,
                UsnLostMarks: lost,
                UsnLostMarksReceipt: new(index, initialRoot.DirIndex, gen, watermark));
            return (ok, captured);
        }

        if (phase == "journal-reset")
        {
            var scanner = new MftScanner();
            var baseResult = new MftScanResult(initialRoot, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, string.Empty);
            scanner.CacheUsnSession('T', index, baseResult);
            scanner.InvalidateUsnCache("T:\\");
        }

        return (ok, null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void MarkNestedFileInHelper(ScanTreeStore store, int nestedIdx)
    {
        store.GetOrCreateDirectoryFacade(nestedIdx).GetFile(0).Delete();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void MarkDirectoryAndNestedFileInHelper(ScanTreeStore store, int branchIdx, int nestedIdx)
    {
        store.GetOrCreateDirectoryFacade(branchIdx).Delete();
        store.GetOrCreateDirectoryFacade(nestedIdx).GetFile(0).Delete();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private (
        WeakReference<ScanTreeStore> StoreWeak,
        WeakReference<DirectorySpace> RootWeak,
        WeakReference<SpaceBase> NestedFileWeak,
        ToastViewModel Undo) CreateFlatArenaAndMarkBranch(bool useApplyScanResult = true)
    {
        var caseDir = Path.Combine(_directory, Guid.NewGuid().ToString("N"));
        var (store, root, _, nestedIdx) = BuildFlatArenaWithIndices(caseDir);

        MarkNestedFileInHelper(store, nestedIdx);
        var nestedFileWeak = new WeakReference<SpaceBase>(store.GetOrCreateDirectoryFacade(nestedIdx).GetFile(0));

        if (useApplyScanResult)
        {
            _scan.ApplyScanResult(root, TimeSpan.FromSeconds(1), null, new ScanNotes(true, 1, 0, 0, 0, 0, 0, UsedUsn: true));
        }
        else
        {
            var node = _factory.CreateRoot(root, new(), null);
            node.IsExpanded = true;
            _scan.Roots.Add(node);
        }

        _scan.Marks.RecountMarked();
        _host.Settle();

        var rootNode = _scan.Roots[0];
        var branchNode = rootNode.Children.Single(static child => child.Name == "branch");
        _scan.SelectSingle(branchNode);
        _host.Settle();

        _scan.MarkSelectedDeleted();
        _host.Settle();

        _scan.SelectSingle(null);
        _host.Settle();

        var undo = _toasts.Toasts.Single(static toast => toast.HasAction && toast.ActionText == "Отменить");
        return (new(store), new(root), nestedFileWeak, undo);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ExecuteUndoOnFlatArena(ToastViewModel undo, WeakReference<DirectorySpace> rootWeak)
    {
        undo.ActionCommand!.Execute(undo);
        _host.Settle();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(CountUndoPins(rootWeak), Is.EqualTo(0));
            Assert.That(_scan.Marks.MarkedCount, Is.EqualTo(1));
            var root = (DirectorySpace)_scan.Roots[0].Space!;
            var branch = root.SubDirectories.Single(static d => d.Name == "branch");
            var nested = branch.SubDirectories.Single(static d => d.Name == "nested");
            Assert.That(branch.IsDeleted, Is.False);
            Assert.That(nested.FileEntries[0].State, Is.EqualTo(SpaceState.Deleted));
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void DropRootsAndSelection()
    {
        _scan.SelectSingle(null);
        _scan.Roots.Clear();
        _scan.Marks.RecountMarked();
        _toasts.Toasts.Clear();
        _host.Settle();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private int CountUndoPins(WeakReference<DirectorySpace> rootWeak)
    {
        return rootWeak.TryGetTarget(out var root) ? _scan.UndoFacadePinCount(root) : 0;
    }

    private static (ScanTreeStore Store, DirectorySpace Root, int NestedIdx) BuildFlatArena(
        string rootPath,
        bool nestedFileDeleted = false)
    {
        var (store, root, _, nestedIdx) = BuildFlatArenaWithIndices(rootPath, nestedFileDeleted);
        return (store, root, nestedIdx);
    }

    private static (ScanTreeStore Store, DirectorySpace Root, int BranchIdx, int NestedIdx) BuildFlatArenaWithIndices(
        string rootPath,
        bool nestedFileDeleted = false)
    {
        var store = new ScanTreeStore(1);
        var writer = new FileSlabWriter(store);
        var rootIdx = store.AllocateDirectorySlot();
        var branchIdx = store.AllocateDirectorySlot();
        var nestedIdx = store.AllocateDirectorySlot();
        var otherIdx = store.AllocateDirectorySlot();

        writer.WriteFiles(
            [
                new FileEntry
                {
                    Size = 64,
                    NameId = store.Names.Intern("deep.bin"),
                    State = nestedFileDeleted ? SpaceState.Deleted : SpaceState.Added,
                },
            ],
            out var nestedStart);
        writer.WriteFiles(
            [new FileEntry { Size = 128, NameId = store.Names.Intern("other.bin"), State = SpaceState.Added }],
            out var otherStart);

        store.GetDirectoryRef(rootIdx) = new()
        {
            NameId = store.Names.Intern(rootPath),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            TotalSize = 192,
            TotalFileCount = 2,
            TotalDirCount = 3,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(branchIdx) = new()
        {
            NameId = store.Names.Intern("branch"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            TotalSize = 64,
            TotalFileCount = 1,
            TotalDirCount = 1,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(nestedIdx) = new()
        {
            NameId = store.Names.Intern("nested"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            FileStart = nestedStart,
            FileCount = 1,
            Size = 64,
            TotalSize = 64,
            TotalFileCount = 1,
            TotalDirCount = 0,
            State = SpaceState.Added,
        };
        store.GetDirectoryRef(otherIdx) = new()
        {
            NameId = store.Names.Intern("other"),
            ParentIndex = -1,
            FirstChildDir = -1,
            NextSiblingDir = -1,
            FileStart = otherStart,
            FileCount = 1,
            Size = 128,
            TotalSize = 128,
            TotalFileCount = 1,
            TotalDirCount = 0,
            State = SpaceState.Added,
        };

        store.LinkChildDirectory(branchIdx, nestedIdx);
        store.LinkChildDirectory(rootIdx, otherIdx);
        store.LinkChildDirectory(rootIdx, branchIdx);
        store.Freeze();

        return (store, store.GetOrCreateDirectoryFacade(rootIdx), branchIdx, nestedIdx);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (
        ScanTreeStore Store,
        DirectorySpace Root,
        ScanNotes FirstNotes,
        ScanNotes SecondNotes,
        WeakReference<MftUsnVolumeIndex> IndexWeak) CaptureEvictedUsnNotes(string caseDir)
    {
        var (store, root, branchIdx, nestedIdx) = BuildFlatArenaWithIndices(caseDir);
        MarkNestedFileInHelper(store, nestedIdx);

        var entries = new MftEntry[32];
        entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
        entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
        entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1 };
        entries[22] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 64, SizeKnown = true };

        var table = new MftTable(entries, new MftStatistics(), [], store);
        var capture = new MftUsnMaterializeCapture(entries.Length);
        capture.FrnLocation[5] = 0;
        capture.FrnSequence[5] = 1;
        capture.FrnLocation[20] = branchIdx;
        capture.FrnSequence[20] = 1;
        capture.FrnLocation[21] = nestedIdx;
        capture.FrnSequence[21] = 1;
        capture.FrnLocation[22] = ~nestedIdx;
        capture.FrnNameId[22] = root.SubDirectories.Single(static d => d.Name == "branch").SubDirectories.Single().FileEntries[0].NameId;
        capture.FrnSequence[22] = 1;

        var usnIndex = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, 100, 0, 1u), table, capture);
        var source = new SingleDeleteUsnSource(deleteFrn: (1UL << MftLayout.ReferenceMaskBits) | 22u, journalNextUsn: 200);
        Assert.That(usnIndex.TryRefresh(source, out _, CancellationToken.None), Is.True);

        var firstLost = usnIndex.PeekLostMarksForRoot(0, out var firstGen, out var firstWatermark);
        var secondLost = usnIndex.PeekLostMarksForRoot(0, out var secondGen, out var secondWatermark);
        var firstNotes = new ScanNotes(
            true,
            1,
            0,
            0,
            0,
            0,
            0,
            UsedUsn: true,
            UsnLostMarks: firstLost,
            UsnLostMarksReceipt: new(usnIndex, 0, firstGen, firstWatermark));
        var secondNotes = new ScanNotes(
            true,
            1,
            0,
            0,
            0,
            0,
            0,
            UsedUsn: true,
            UsnLostMarks: secondLost,
            UsnLostMarksReceipt: new(usnIndex, 0, secondGen, secondWatermark));

        return (store, root, firstNotes, secondNotes, new(usnIndex));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ForceFullGc()
    {
#pragma warning disable S1215
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
#pragma warning restore S1215
    }

    private sealed class SingleDeleteUsnSource(ulong deleteFrn, long journalNextUsn) : IMftUsnSource
    {
        private bool _sent;

        public bool TryQueryJournal(out MftUsnJournalInfo info, out MftUsnErrorKind error, out int win32Error)
        {
            info = new(1UL, 0, journalNextUsn, 0, 1u);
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
            if (!_sent)
            {
                _sent = true;
                destination.Add(new MftUsnEvent(deleteFrn, 0x8000_0200u));
            }

            nextUsn = journalNextUsn;
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryFetchFileRecord(int recordNumber, out MftUsnRecord record, out MftUsnErrorKind error, out int win32Error)
        {
            record = default;
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryQueryLiveFileSize(ulong frn, out long size)
        {
            size = 0;
            return false;
        }

        public void Dispose()
        {
        }
    }

    private sealed class ScriptedUsnSource(
        long journalNextUsn,
        IReadOnlyList<MftUsnEvent> events,
        IReadOnlyDictionary<int, MftUsnRecord> records) : IMftUsnSource
    {
        private bool _sent;

        public bool TryQueryJournal(out MftUsnJournalInfo info, out MftUsnErrorKind error, out int win32Error)
        {
            info = new(1UL, 0, journalNextUsn, 0, 1u);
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
            if (!_sent)
            {
                _sent = true;

                for (var i = 0; i < events.Count; i++)
                {
                    destination.Add(events[i]);
                }
            }

            nextUsn = journalNextUsn;
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryFetchFileRecord(int recordNumber, out MftUsnRecord record, out MftUsnErrorKind error, out int win32Error)
        {
            record = records.TryGetValue(recordNumber, out var found) ? found : default;
            error = MftUsnErrorKind.None;
            win32Error = 0;
            return true;
        }

        public bool TryQueryLiveFileSize(ulong frn, out long size)
        {
            size = 0;
            return false;
        }

        public void Dispose()
        {
        }
    }

    private readonly record struct UsnScenarioResult(
        DirectorySpace Root,
        int LostMarks,
        bool UsedUsn,
        int ExtraNames,
        MftUsnLostMarksReceipt Receipt);

    private sealed class UsnScenarioHarness
    {
        private readonly List<MftUsnEvent> _pendingEvents = [];
        private readonly Dictionary<int, MftUsnRecord> _records = [];
        private readonly int _subIdx;
        private readonly int _childIdx;
        private long _nextUsn = 100;

        public string RootPath { get; }

        public string SubPath { get; }

        public string ChildPath { get; }

        public MftUsnVolumeIndex Index { get; }

        public UsnScenarioHarness(string rootPath)
        {
            RootPath = rootPath;
            SubPath = Path.Combine(rootPath, "Sub");
            ChildPath = Path.Combine(SubPath, "Child");

            var store = new ScanTreeStore(1);
            var writer = new FileSlabWriter(store);
            var rootIdx = store.AllocateDirectorySlot();
            var otherIdx = store.AllocateDirectorySlot();
            _subIdx = store.AllocateDirectorySlot();
            _childIdx = store.AllocateDirectorySlot();

            var primaryNameId = store.Names.Intern("primary.bin");
            var goneNameId = store.Names.Intern("gone.bin");
            var keptNameId = store.Names.Intern("kept.bin");
            var liveNameId = store.Names.Intern("live.bin");
            var innerNameId = store.Names.Intern("inner.bin");

            writer.WriteFiles(
                [new FileEntry { Size = 100, NameId = primaryNameId, State = SpaceState.Added }],
                out var otherStart);
            writer.WriteFiles(
                [
                    new FileEntry { Size = 200, NameId = goneNameId, State = SpaceState.Added },
                    new FileEntry { Size = 300, NameId = keptNameId, State = SpaceState.Added },
                    new FileEntry { Size = 400, NameId = liveNameId, State = SpaceState.Added },
                ],
                out var subStart);
            writer.WriteFiles(
                [new FileEntry { Size = 500, NameId = innerNameId, State = SpaceState.Added }],
                out var childStart);

            store.SetFileIdentity(otherStart, 0, MftLayout.MakeFrn(30, 1));
            store.SetFileIdentity(subStart, 0, MftLayout.MakeFrn(31, 1));
            store.SetFileIdentity(subStart, 1, MftLayout.MakeFrn(32, 1));
            store.SetFileIdentity(subStart, 2, MftLayout.MakeFrn(33, 1));
            store.SetFileIdentity(childStart, 0, MftLayout.MakeFrn(35, 1));

            store.GetDirectoryRef(rootIdx) = new()
            {
                NameId = store.Names.Intern(rootPath),
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                TotalSize = 1500,
                TotalFileCount = 5,
                TotalDirCount = 3,
                State = SpaceState.Added,
            };
            store.GetDirectoryRef(otherIdx) = new()
            {
                NameId = store.Names.Intern("Other"),
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                FileStart = otherStart,
                FileCount = 1,
                Size = 100,
                TotalSize = 100,
                TotalFileCount = 1,
                TotalDirCount = 0,
                State = SpaceState.Added,
            };
            store.GetDirectoryRef(_subIdx) = new()
            {
                NameId = store.Names.Intern("Sub"),
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                FileStart = subStart,
                FileCount = 3,
                Size = 900,
                TotalSize = 1400,
                TotalFileCount = 4,
                TotalDirCount = 1,
                State = SpaceState.Added,
            };
            store.GetDirectoryRef(_childIdx) = new()
            {
                NameId = store.Names.Intern("Child"),
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                FileStart = childStart,
                FileCount = 1,
                Size = 500,
                TotalSize = 500,
                TotalFileCount = 1,
                TotalDirCount = 0,
                State = SpaceState.Added,
            };

            store.LinkChildDirectory(_subIdx, _childIdx);
            store.LinkChildDirectory(rootIdx, otherIdx);
            store.LinkChildDirectory(rootIdx, _subIdx);
            store.Freeze();
            store.StampSnapshotSequence();

            var entries = new MftEntry[40];
            entries[5] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1 };
            entries[20] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
            entries[21] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 5, ParentSequence = 1 };
            entries[30] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 20, ParentSequence = 1, Size = 100, SizeKnown = true };
            entries[31] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 200, SizeKnown = true };
            entries[32] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 300, SizeKnown = true };
            entries[33] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1, Size = 400, SizeKnown = true };
            entries[34] = new MftEntry { Present = true, IsDirectory = true, HasName = true, Sequence = 1, Parent = 21, ParentSequence = 1 };
            entries[35] = new MftEntry { Present = true, HasName = true, Sequence = 1, Parent = 34, ParentSequence = 1, Size = 500, SizeKnown = true };

            var table = new MftTable(entries, new MftStatistics(), [], store);
            var capture = new MftUsnMaterializeCapture(entries.Length);
            capture.FrnLocation[5] = rootIdx;
            capture.FrnSequence[5] = 1;
            capture.FrnLocation[20] = otherIdx;
            capture.FrnSequence[20] = 1;
            capture.FrnLocation[21] = _subIdx;
            capture.FrnSequence[21] = 1;
            capture.FrnLocation[30] = ~otherIdx;
            capture.FrnNameId[30] = primaryNameId;
            capture.FrnSequence[30] = 1;
            capture.FrnLocation[31] = ~_subIdx;
            capture.FrnNameId[31] = goneNameId;
            capture.FrnSequence[31] = 1;
            capture.FrnLocation[32] = ~_subIdx;
            capture.FrnNameId[32] = keptNameId;
            capture.FrnSequence[32] = 1;
            capture.FrnLocation[33] = ~_subIdx;
            capture.FrnNameId[33] = liveNameId;
            capture.FrnSequence[33] = 1;
            capture.FrnLocation[34] = _childIdx;
            capture.FrnSequence[34] = 1;
            capture.FrnLocation[35] = ~_childIdx;
            capture.FrnNameId[35] = innerNameId;
            capture.FrnSequence[35] = 1;

            Index = new MftUsnVolumeIndex(store, new MftUsnJournalInfo(1UL, 0, _nextUsn, 0, 1u), table, capture);
        }

        public static DirectorySpace BuildColdSub(string rootPath)
        {
            var subPath = Path.Combine(rootPath, "Sub");
            var store = new ScanTreeStore(1);
            var writer = new FileSlabWriter(store);
            var subIdx = store.AllocateDirectorySlot();
            var childIdx = store.AllocateDirectorySlot();

            var keptNameId = store.Names.Intern("kept.bin");
            var liveNameId = store.Names.Intern("live.bin");
            var innerNameId = store.Names.Intern("inner.bin");

            writer.WriteFiles(
                [
                    new FileEntry { Size = 300, NameId = keptNameId, State = SpaceState.Added },
                    new FileEntry { Size = 400, NameId = liveNameId, State = SpaceState.Added },
                ],
                out var subStart);
            writer.WriteFiles(
                [new FileEntry { Size = 500, NameId = innerNameId, State = SpaceState.Added }],
                out var childStart);

            store.GetDirectoryRef(subIdx) = new()
            {
                NameId = store.Names.Intern(subPath),
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                FileStart = subStart,
                FileCount = 2,
                Size = 700,
                TotalSize = 1200,
                TotalFileCount = 3,
                TotalDirCount = 1,
                State = SpaceState.Added,
            };
            store.GetDirectoryRef(childIdx) = new()
            {
                NameId = store.Names.Intern("Child"),
                ParentIndex = -1,
                FirstChildDir = -1,
                NextSiblingDir = -1,
                FileStart = childStart,
                FileCount = 1,
                Size = 500,
                TotalSize = 500,
                TotalFileCount = 1,
                TotalDirCount = 0,
                State = SpaceState.Added,
            };

            store.LinkChildDirectory(subIdx, childIdx);
            store.Freeze();
            store.StampSnapshotSequence();
            return store.GetOrCreateDirectoryFacade(subIdx);
        }

        public void AddAlias()
        {
            _records[30] = new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "primary.bin",
                Size = 100,
                SizeKnown = true,
                TotalNameCount = 2,
                Alternates = [new MftUsnNameEntry(21, 1, "alias.bin", 1)],
            };
            _pendingEvents.Add(new(MftLayout.MakeFrn(30, 1), 0x8001_0000u));
            _nextUsn += 100;
        }

        public void RemoveAlias()
        {
            _records[30] = new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "primary.bin",
                Size = 100,
                SizeKnown = true,
                TotalNameCount = 1,
            };
            _pendingEvents.Add(new(MftLayout.MakeFrn(30, 1), 0x8001_0000u));
            _nextUsn += 100;
        }

        public void DeleteGone()
        {
            _records[31] = default;
            _pendingEvents.Add(new(MftLayout.MakeFrn(31, 1), 0x8000_0200u));
            _nextUsn += 100;
        }

        public void ReplaceGoneAtSamePath()
        {
            _records[31] = default;
            _records[36] = new MftUsnRecord
            {
                Exists = true,
                Sequence = 1,
                PrimaryParent = 21,
                PrimaryParentSequence = 1,
                PrimaryName = "gone.bin",
                Size = 990,
                SizeKnown = true,
                TotalNameCount = 1,
            };
            _pendingEvents.Add(new(MftLayout.MakeFrn(31, 1), 0x8000_0200u));
            _pendingEvents.Add(new(MftLayout.MakeFrn(36, 1), 0x8000_0100u));
            _nextUsn += 100;
        }

        public void ObserveParentAlreadyGone()
        {
            _records[21] = default;
            _pendingEvents.Add(new(MftLayout.MakeFrn(21, 1), 0x8000_8000u));
            _nextUsn += 100;
        }

        public void MoveChildAndDeleteOldParent()
        {
            _records[34] = new MftUsnRecord
            {
                Exists = true,
                IsDirectory = true,
                Sequence = 1,
                PrimaryParent = 20,
                PrimaryParentSequence = 1,
                PrimaryName = "Child",
                TotalNameCount = 1,
            };
            _records[21] = default;
            _pendingEvents.Add(new(MftLayout.MakeFrn(34, 1), 0x8000_2000u));
            _pendingEvents.Add(new(MftLayout.MakeFrn(21, 1), 0x8000_0200u));
            _nextUsn += 100;
        }

        public UsnScenarioResult ScanRoot(MftUsnLostMarksMode mode = MftUsnLostMarksMode.Peek)
        {
            return ScanDir(0, RootPath, mode);
        }

        public UsnScenarioResult ScanSub(MftUsnLostMarksMode mode = MftUsnLostMarksMode.Peek)
        {
            return ScanDir(_subIdx, SubPath, mode);
        }

        public UsnScenarioResult ScanChild(MftUsnLostMarksMode mode = MftUsnLostMarksMode.Peek)
        {
            return ScanDir(_childIdx, ChildPath, mode);
        }

        private UsnScenarioResult ScanDir(int dirIndex, string path, MftUsnLostMarksMode mode)
        {
            if (_pendingEvents.Count > 0)
            {
                var source = new ScriptedUsnSource(_nextUsn, [.. _pendingEvents], new Dictionary<int, MftUsnRecord>(_records));
                _pendingEvents.Clear();
                Assert.That(Index.TryRefresh(source, out _, CancellationToken.None), Is.True);
            }

            var info = new DirectoryInfo(path);
            var root = Index.ResolveSubtreeRoot(dirIndex, info, out var extraNames, out _);
            root.FixAbsolutePath(info);

            if (mode == MftUsnLostMarksMode.None)
            {
                return new(root, 0, true, (int)extraNames, default);
            }

            if (mode == MftUsnLostMarksMode.Consume)
            {
                return new(root, Index.ConsumeLostMarksForRoot(dirIndex), true, (int)extraNames, default);
            }

            var lost = Index.PeekLostMarksForRoot(dirIndex, out var gen, out var watermark);
            return new(root, lost, true, (int)extraNames, new(Index, dirIndex, gen, watermark));
        }
    }
}
