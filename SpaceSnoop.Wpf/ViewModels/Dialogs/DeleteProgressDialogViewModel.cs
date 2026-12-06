using KeepShell.Diagnostics;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;

namespace SpaceSnoop.Wpf.ViewModels.Dialogs;

public sealed partial class DeleteProgressDialogViewModel : OperationDialogViewModelBase
{
    private readonly bool _basePermanent;
    private readonly PerformanceMonitor _monitor;
    private readonly PerformanceOperations _operations;
    private readonly ShellPreferences _preferences;
    private readonly UiProgressPoller _progressPoller;
    private readonly ILogger _logger;
    private readonly Action<SpaceBase>? _unmark;
    private readonly string _runId = Guid.NewGuid().ToString("N")[..8];

    private bool _allPermanent;
    private bool _forcedByNetwork;
    private bool _isMixed;
    private int _networkCount;
    private int _recycleCount;
    private int _permanentCount;
    private long _recycleBytes;
    private long _permanentBytes;

    private long _totalBytes;
    private DeleteOperationDiagnostics _diagnostics;
    private DeleteProgressState? _progress;
    private long _freedBytes;
    private long _recycledBytes;
    private int _deleted;
    private int _failed;
    private int _processed;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExcludeCommand))]
    private DeleteRowViewModel? _selectedItem;

    [ObservableProperty]
    private string _freedText;

    [ObservableProperty]
    private string? _diagnosticsText;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChunkStalled))]
    private bool _isChunkRunning;

    [ObservableProperty]
    private string? _batchCaption;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsChunkStalled))]
    private string? _chunkElapsedText;

    [ObservableProperty]
    private int _followIndex = -1;

    public ObservableCollection<DeleteRowViewModel> Items { get; }

    public string WidestSizeText { get; }

    public IReadOnlyList<SpaceBase> DeletedItems { get; private set; } = [];

    public override string Title => LocalizationSource.Instance.Get("Dialog.Delete.Title");

    public string ActionVerb => IsMixed
        ? LocalizationSource.Instance.Get("Dialog.Delete.VerbMixed")
        : LocalizationSource.Instance.Get(_allPermanent ? "Dialog.Delete.VerbPerm" : "Dialog.Delete.VerbBin");

    public bool ForcedByNetwork
    {
        get => _forcedByNetwork;
        private set => SetProperty(ref _forcedByNetwork, value);
    }

    public bool IsMixed
    {
        get => _isMixed;
        private set => SetProperty(ref _isMixed, value);
    }

    public string NetworkWarningText => LocalizationSource.Instance.Get(IsMixed ? "Dialog.Delete.NetworkMixed" : "Dialog.Delete.NetworkPerm");

    public string StartButtonText => IsMixed
        ? LocalizationSource.Instance.Get("Dialog.Delete.StartMixed")
        : LocalizationSource.Instance.Get(_allPermanent ? "Dialog.Delete.StartPerm" : "Dialog.Delete.StartBin");

    public string IntroText => IsMixed
        ? LocalizationSource.Instance.Format(
            "Dialog.Delete.IntroMixed",
            LocalizationSource.Instance.PluralFormat(_recycleCount, "Cleanup.Target.ObjectWord"),
            SizeFormatter.Format(_recycleBytes),
            LocalizationSource.Instance.PluralFormat(_permanentCount, "Cleanup.Target.ObjectWord"),
            SizeFormatter.Format(_permanentBytes))
        : LocalizationSource.Instance.Format(
            "Dialog.Delete.IntroUniform",
            ActionVerb,
            LocalizationSource.Instance.PluralFormat(Items.Count, "Cleanup.Target.ObjectWord"),
            SizeFormatter.Format(_totalBytes));

    public string CancelHint => IsMixed
        ? LocalizationSource.Instance.Format("Dialog.Delete.CancelHintMixed", LocalizationSource.Instance.PluralFormat(RecycleChunkSize, "Cleanup.Target.ObjectWord"))
        : _allPermanent
            ? LocalizationSource.Instance.Get("Dialog.Delete.CancelHintPerm")
            : LocalizationSource.Instance.Format("Dialog.Delete.CancelHintBin", LocalizationSource.Instance.PluralFormat(RecycleChunkSize, "Cleanup.Target.ObjectWord"));

    public string CancelCaption => LocalizationSource.Instance.Get(CancelRequested ? "Dialog.Delete.CancelRequested" : "Dialog.Delete.CancelAction");

    public string FreedCaption => LocalizationSource.Instance.Get(!_allPermanent && !IsMixed ? "Dialog.Delete.FreedBin" : "Dialog.Delete.FreedDone");

    public bool IsChunkStalled => IsChunkRunning && ChunkElapsedText is not null;

    protected override string RunningStatus => LocalizationSource.Instance.Get("Dialog.Delete.Running");

    protected override bool CloseResult => _deleted > 0;

    protected override bool HasFailedItems => _failed > 0;

    private int RecycleChunkSize => Math.Clamp(AppDefaults.DeleteRecycleChunkSize, 1, Math.Max(_recycleCount, 1));

    private int FirstChunkSize => Items.Count > 0 && Items[0].IsPermanent ? 1 : RecycleChunkSize;

    public DeleteProgressDialogViewModel(
        IReadOnlyList<SpaceBase> items,
        bool permanent,
        PerformanceMonitor monitor,
        PerformanceOperations operations,
        ShellPreferences preferences,
        IUiDispatcher uiDispatcher,
        ILogger logger,
        Action<SpaceBase>? unmark = null,
        IReadOnlySet<SpaceBase>? withoutRecycleBin = null)
    {
        _basePermanent = permanent;
        _monitor = monitor;
        _operations = operations;
        _preferences = preferences;
        _progressPoller = new(uiDispatcher, OnProgressTick);
        _logger = logger;
        _unmark = unmark;

        var count = items.Count;
        var rows = new DeleteRowViewModel[count];
        var widestSizeText = string.Empty;

        for (var i = 0; i < count; i++)
        {
            var item = items[i];
            var isWithoutRecycleBin = withoutRecycleBin?.Contains(item) ?? false;
            var isRowPermanent = permanent || isWithoutRecycleBin;
            var row = new DeleteRowViewModel(item, isRowPermanent, isWithoutRecycleBin);
            rows[i] = row;

            if (isWithoutRecycleBin)
            {
                _networkCount++;
            }

            if (isRowPermanent)
            {
                _permanentCount++;
                _permanentBytes += row.SizeBytes;
            }
            else
            {
                _recycleCount++;
                _recycleBytes += row.SizeBytes;
            }

            if (row.SizeText.Length > widestSizeText.Length)
            {
                widestSizeText = row.SizeText;
            }
        }

        _totalBytes = _recycleBytes + _permanentBytes;
        _forcedByNetwork = _networkCount > 0;
        _isMixed = !permanent && _recycleCount > 0 && _permanentCount > 0;
        _allPermanent = permanent || (count > 0 && _recycleCount == 0);

        Items = new(rows);
        SelectedItem = count > 0 ? Items[0] : null;
        _diagnostics = new(_allPermanent, count, _totalBytes, monitor, operations, preferences);

        CountText = $"0 / {count}";

        WidestSizeText = widestSizeText;
        _freedText = SizeFormatter.Format(0);
    }

    internal static string? DescribeBatch(int firstIndex, int lastIndex, int total)
    {
        return firstIndex == lastIndex ? null : LocalizationSource.Instance.Format("Dialog.Delete.ItemsSpan", firstIndex + 1, lastIndex + 1, total);
    }

    internal static string? DescribeElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.FromSeconds(1))
        {
            return null;
        }

        return elapsed.TotalSeconds < 60
            ? LocalizationSource.Instance.Format("Dialog.Delete.ElapsedSeconds", (int)elapsed.TotalSeconds)
            : LocalizationSource.Instance.Format("Dialog.Delete.ElapsedDuration", PerformanceText.Duration(elapsed));
    }

    internal static int FirstUnfinished(IReadOnlyList<DeleteRowViewModel> rows, int firstIndex, int lastIndex)
    {
        var end = Math.Min(lastIndex, rows.Count - 1);

        for (var index = Math.Max(firstIndex, 0); index <= end; index++)
        {
            if (rows[index].State is not (DeleteRowState.Done or DeleteRowState.Failed))
            {
                return index;
            }
        }

        return end;
    }

    protected override bool CanStart()
    {
        return base.CanStart() && Items.Count > 0;
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(CancelRequested))
        {
            OnPropertyChanged(nameof(CancelCaption));
        }
    }

    private void OnProgressTick()
    {
        if (_progress is not { } progress)
        {
            return;
        }

        var snapshot = progress.CreateSnapshot();

        foreach (var tick in snapshot.Updates)
        {
            ApplyTick(tick);
        }

        if ((uint)snapshot.CurrentIndex < (uint)Items.Count)
        {
            CurrentPath = Items[snapshot.CurrentIndex].Path;
        }

        ApplyAggregate(snapshot.Freed, snapshot.Recycled, snapshot.Completed, snapshot.Failed);
        ApplyChunk(snapshot.Chunk);

        DiagnosticsText = _diagnostics.Report(_processed, _freedBytes + _recycledBytes);
    }

    private void ApplyChunk(in DeleteChunkProgress chunk)
    {
        if (!chunk.Running)
        {
            ClearPulse();
            return;
        }

        BatchCaption = DescribeBatch(chunk.FirstIndex, chunk.LastIndex, Items.Count);
        ChunkElapsedText = DescribeElapsed(Stopwatch.GetElapsedTime(chunk.StartedTimestamp));
        FollowIndex = FirstUnfinished(Items, chunk.FirstIndex, chunk.LastIndex);
        IsChunkRunning = true;
    }

    private void ClearPulse()
    {
        IsChunkRunning = false;
        BatchCaption = null;
        ChunkElapsedText = null;
        FollowIndex = -1;
    }

    private void ApplyTick(DeleteTick tick)
    {
        var row = Items[tick.Index];
        row.State = tick.State;

        if (tick.Error is not null)
        {
            row.Error = tick.Error;
        }
    }

    private void ApplyAggregate(long freed, long recycled, int completed, int failed)
    {
        _freedBytes = freed;
        _recycledBytes = recycled;
        _deleted = completed;
        _failed = failed;
        _processed = completed + failed;
        CountText = $"{completed} / {Items.Count}";
        FreedText = SizeFormatter.Format(!_allPermanent && !IsMixed ? recycled : freed);
        ProgressValue = Items.Count > 0 ? Math.Clamp((double)_processed / Items.Count, 0d, 1d) : 0d;
    }
}
