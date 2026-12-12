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

    public override string Title => Strings.Settings_Section_Delete;

    public string ActionVerb => IsMixed
        ? Strings.Dialog_Delete_VerbMixed
        : _allPermanent
            ? Strings.Dialog_Delete_VerbPerm
            : Strings.Dialog_Delete_VerbBin;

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

    public string NetworkWarningText => IsMixed
        ? Strings.Dialog_Delete_NetworkMixed
        : Strings.Dialog_Delete_NetworkPerm;

    public string StartButtonText => IsMixed
        ? Strings.Dialog_Delete_StartMixed
        : _allPermanent
            ? Strings.Dialog_Delete_StartPerm
            : Strings.Schedule_Card_Delete;

    public string IntroText => IsMixed
        ? Strings.Format_Dialog_Delete_IntroMixed($"{_recycleCount} {Strings.Format_Scan_Inspector_ObjectWord(_recycleCount)}", SizeFormatter.Format(_recycleBytes), $"{_permanentCount} {Strings.Format_Scan_Inspector_ObjectWord(_permanentCount)}", SizeFormatter.Format(_permanentBytes))
        : Strings.Format_Dialog_Delete_IntroUniform(ActionVerb, $"{Items.Count} {Strings.Format_Scan_Inspector_ObjectWord(Items.Count)}", SizeFormatter.Format(_totalBytes));

    public string CancelHint => IsMixed
        ? Strings.Format_Dialog_Delete_CancelHintMixed($"{RecycleChunkSize} {Strings.Format_Scan_Inspector_ObjectWord(RecycleChunkSize)}")
        : _allPermanent
            ? Strings.Dialog_Delete_CancelHintPerm
            : Strings.Format_Dialog_Delete_CancelHintBin($"{RecycleChunkSize} {Strings.Format_Scan_Inspector_ObjectWord(RecycleChunkSize)}");

    public string CancelCaption => CancelRequested ? Strings.Dialog_Delete_CancelRequested : Strings.Dialog_Delete_CancelAction;

    public string FreedCaption => !_allPermanent && !IsMixed ? Strings.Dialog_Delete_FreedBin : Strings.Dialog_Delete_FreedDone;

    public bool IsChunkStalled => IsChunkRunning && ChunkElapsedText is not null;

    protected override string RunningStatus => Strings.Dialog_Delete_Running;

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
        return firstIndex == lastIndex ? null : Strings.Format_Dialog_Delete_ItemsSpan(firstIndex + 1, lastIndex + 1, total);
    }

    internal static string? DescribeElapsed(TimeSpan elapsed)
    {
        if (elapsed < TimeSpan.FromSeconds(1))
        {
            return null;
        }

        return elapsed.TotalSeconds < 60
            ? Strings.Format_Dialog_Delete_ElapsedSeconds((int)elapsed.TotalSeconds)
            : Strings.Format_Dialog_Delete_ElapsedDuration(PerformanceText.Duration(elapsed));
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
