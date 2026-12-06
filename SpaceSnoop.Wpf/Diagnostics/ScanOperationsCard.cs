using KeepShell.Diagnostics;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.Diagnostics;

public sealed partial class ScanOperationsCard : ObservableObject, IDiagnosticsCard
{
    private readonly PerformanceOperations _operations;

    private readonly IUiTimer _timer;

    private bool _active;

    private PerformanceOperationTile _tile;

    public string Title => _tile.Caption;

    public DiagnosticsCardState State =>
        (_operations.Current ?? _operations.Last) switch
        {
            null => DiagnosticsCardState.Unknown,
            { Traversal.FailedDirectories: > 0 } or { Notes.HasDrops: true } => DiagnosticsCardState.Warning,
            _ => DiagnosticsCardState.Ok,
        };

    public IReadOnlyList<DiagnosticsCardRow> Rows { get; private set; } = [];

    public ICommand? Command => ClearRunCommand;

    public string? CommandCaption => Strings.Diag_Card_ClearRun;

    public ScanOperationsCard(PerformanceOperations operations, IUiDispatcher dispatcher)
    {
        _operations = operations;
        _timer = dispatcher.CreateTimer(TimeSpan.FromMilliseconds(AppDefaults.PerformanceOperationRefreshMs), Refresh);
        _tile = PerformanceText.TileOperation(operations.Current, operations.Last);
        Rows = BuildRows();

        _operations.Changed += OnOperationsChanged;
    }

    public void SetActive(bool active)
    {
        _active = active;

        if (!active)
        {
            _timer.Stop();

            return;
        }

        Refresh();
        SyncTimer();
    }

    [RelayCommand(CanExecute = nameof(CanClearRun))]
    private void ClearRun()
    {
        _operations.ClearRun();
    }

    private bool CanClearRun()
    {
        return _operations.Last is not null;
    }

    private void OnOperationsChanged(object? sender, EventArgs e)
    {
        Refresh();
        SyncTimer();
    }

    private void SyncTimer()
    {
        if (_active && _operations.Current is not null)
        {
            _timer.Start();

            return;
        }

        _timer.Stop();
    }

    private void Refresh()
    {
        _tile = PerformanceText.TileOperation(_operations.Current, _operations.Last);
        Rows = BuildRows();

        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(Rows));
        ClearRunCommand.NotifyCanExecuteChanged();
    }

    private IReadOnlyList<DiagnosticsCardRow> BuildRows()
    {
        if (_operations.Current is null && _operations.Last is null)
        {
            return
            [
                new(Strings.Diag_Card_Runs, Strings.Diag_Card_NotRun)
                {
                    Hint = Strings.Diag_Card_RunsHint,
                },
            ];
        }

        var rows = new List<DiagnosticsCardRow>(4)
        {
            new(Strings.Diag_Card_Duration, _tile.Value),
            new(Strings.Diag_Card_Volume, _tile.Volume),
            new(Strings.Diag_Card_Speed, _tile.Rate),
        };

        if (_tile.Traversal is { } traversal)
        {
            rows.Add(
                new(Strings.Diag_Card_Traversal, traversal)
                {
                    Hint = _tile.TraversalDetail,
                });
        }

        if ((_operations.Current ?? _operations.Last)?.Notes is { HasDrops: true } notes
            && ScanDropNote.Describe(notes.DroppedObjects, notes.UnknownSizeFiles, notes.PartialRecords) is { } drops)
        {
            rows.Add(
                new(Strings.Diag_Card_MftIncomplete, drops)
                {
                    Hint = ScanDropNote.Explain(notes.DroppedObjects, notes.DroppedBytes, notes.UnknownSizeFiles, notes.PartialRecords),
                });
        }

        return rows;
    }
}
