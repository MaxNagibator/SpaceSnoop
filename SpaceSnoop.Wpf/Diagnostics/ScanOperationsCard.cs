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

    public string? CommandCaption => LocalizationSource.Instance.Get("Diag.Card.ClearRun");

    public ScanOperationsCard(PerformanceOperations operations, IUiDispatcher dispatcher)
    {
        _operations = operations;
        _timer = dispatcher.CreateTimer(TimeSpan.FromMilliseconds(AppDefaults.PerformanceOperationRefreshMs), Refresh);
        _tile = PerformanceText.TileOperation(operations.Current, operations.Last);
        Rows = BuildRows();

        _operations.Changed += OnOperationsChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(CommandCaption));
        Refresh();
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
                new(LocalizationSource.Instance.Get("Diag.Card.Runs"), LocalizationSource.Instance.Get("Diag.Card.NotRun"))
                {
                    Hint = LocalizationSource.Instance.Get("Diag.Card.RunsHint"),
                },
            ];
        }

        var rows = new List<DiagnosticsCardRow>(4)
        {
            new(LocalizationSource.Instance.Get("Diag.Card.Duration"), _tile.Value),
            new(LocalizationSource.Instance.Get("Diag.Card.Volume"), _tile.Volume),
            new(LocalizationSource.Instance.Get("Diag.Card.Speed"), _tile.Rate),
        };

        if (_tile.Traversal is { } traversal)
        {
            rows.Add(
                new(LocalizationSource.Instance.Get("Diag.Card.Traversal"), traversal)
                {
                    Hint = _tile.TraversalDetail,
                });
        }

        if ((_operations.Current ?? _operations.Last)?.Notes is { HasDrops: true } notes
            && ScanDropNote.Describe(notes.DroppedObjects, notes.UnknownSizeFiles, notes.PartialRecords) is { } drops)
        {
            rows.Add(
                new(LocalizationSource.Instance.Get("Diag.Card.MftIncomplete"), drops)
                {
                    Hint = ScanDropNote.Explain(notes.DroppedObjects, notes.DroppedBytes, notes.UnknownSizeFiles, notes.PartialRecords),
                });
        }

        return rows;
    }
}
