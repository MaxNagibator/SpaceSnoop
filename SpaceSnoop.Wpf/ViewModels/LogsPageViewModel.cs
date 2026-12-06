using KeepShell.Bootstrap;
using KeepShell.Diagnostics;
using KeepShell.Services;
using KeepShell.Services.Platform;
using KeepShell.ViewModels;
using Serilog.Events;
using SpaceSnoop.Wpf.Diagnostics;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace SpaceSnoop.Wpf.ViewModels;

public sealed partial class LogsPageViewModel : ObservableObject, IPageHeader, IDisposable
{
    private const int Capacity = 1000;
    private const int MaxBatchPerTick = 256;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromMilliseconds(150);

    private readonly LogsViewModel _inner;

    private readonly WpfLogSink _sink;

    private readonly DiagnosticsCollector _diagnostics;

    private readonly ErrorReportService _errorReportService;

    private readonly IClipboardService _clipboard;

    private readonly IShellLauncher _shell;

    private readonly ILogger<LogsPageViewModel> _logger;

    private readonly Queue<LogEvent> _buffer = new(Capacity);

    private readonly SourceContextLogFilter _sourceFilter = new();

    private readonly ConcurrentQueue<LogEvent> _pendingEvents = new();

    private readonly IUiTimer _flushTimer;

    private readonly IDisposable _sinkSubscription;

    public string PageTitle => LocalizationSource.Instance.Get("Logs.Page.Title");

    public string? PageDescription => LocalizationSource.Instance.Get("Logs.Page.Description");

    public ObservableCollection<LogRowViewModel> Items { get; } = [];

    public IReadOnlyList<ILogsPanel> Panels => _inner.Panels;

    public IReadOnlyList<LogEventLevel> Levels => _inner.Levels;

    public string LogsDirectory => _inner.LogsDirectory;

    public LogEventLevel MinimumLevel
    {
        get => _inner.MinimumLevel;
        set
        {
            if (_inner.MinimumLevel == value)
            {
                return;
            }

            _inner.MinimumLevel = value;
            RebuildItems();
            OnPropertyChanged();
        }
    }

    public bool IsPaused
    {
        get => _inner.IsPaused;
        set
        {
            if (_inner.IsPaused == value)
            {
                return;
            }

            _inner.IsPaused = value;
            OnPropertyChanged();
            OnPauseStateChanged();
        }
    }

    public bool AutoScroll
    {
        get => _inner.AutoScroll;
        set
        {
            if (_inner.AutoScroll == value)
            {
                return;
            }

            _inner.AutoScroll = value;
            OnPropertyChanged();
        }
    }

    public bool WrapText
    {
        get => _inner.WrapText;
        set
        {
            if (_inner.WrapText == value)
            {
                return;
            }

            _inner.WrapText = value;
            OnPropertyChanged();
        }
    }

    public string SearchText
    {
        get => _inner.SearchText;
        set
        {
            if (string.Equals(_inner.SearchText, value, StringComparison.Ordinal))
            {
                return;
            }

            _inner.SearchText = value;
            RebuildItems();
            OnPropertyChanged();
        }
    }

    public string SourceFilterText
    {
        get => _inner.SourceFilterText;
        set
        {
            if (string.Equals(_inner.SourceFilterText, value, StringComparison.Ordinal))
            {
                return;
            }

            _inner.SourceFilterText = value;
            _sourceFilter.SetFilter(value);
            RebuildItems();
            OnPropertyChanged();
        }
    }

    public string PauseCaption => LocalizationSource.Instance.Get(IsPaused ? "Ui.Logs.Resume" : "Ui.Logs.Pause");

    public string PauseTooltip => LocalizationSource.Instance.Get(IsPaused ? "Ui.Logs.ResumeTip" : "Ui.Logs.PauseTip");

    public IRelayCommand OpenLogsFolderCommand => _inner.OpenLogsFolderCommand;

    public LogsPageViewModel(
        LogsViewModel inner,
        WpfLogSink sink,
        DiagnosticsCollector diagnostics,
        ErrorReportService errorReportService,
        IClipboardService clipboard,
        IShellLauncher shell,
        IUiDispatcher uiDispatcher,
        ILogger<LogsPageViewModel> logger)
    {
        _inner = inner;
        _sink = sink;
        _diagnostics = diagnostics;
        _errorReportService = errorReportService;
        _clipboard = clipboard;
        _shell = shell;
        _logger = logger;

        _sourceFilter.SetFilter(_inner.SourceFilterText);
        _inner.PropertyChanged += OnInnerPropertyChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());

        _sinkSubscription = _sink.Subscribe(OnEmitted);
        DrainPending(int.MaxValue);

        _flushTimer = uiDispatcher.CreateTimer(FlushInterval, Flush);
        _flushTimer.Start();
    }

    public void SetPageActive(bool active)
    {
        _inner.SetPageActive(active);
    }

    public void Dispose()
    {
        _flushTimer.Stop();
        _sinkSubscription.Dispose();
        _inner.PropertyChanged -= OnInnerPropertyChanged;
    }

    [RelayCommand]
    private void Clear()
    {
        while (_pendingEvents.TryDequeue(out _))
        {
        }

        _buffer.Clear();
        Items.Clear();
        _inner.ClearCommand.Execute(null);
    }

    [RelayCommand]
    private void ReportIssue()
    {
        try
        {
            var payload = _errorReportService.Build(null, LocalizationSource.Instance.Get("Logs.Report.Subject"));
            _clipboard.TrySetText(payload.LogClipboard);
            _shell.Open(payload.IssueUrl);
        }
        catch (Exception ex)
        {
            _logger.LogsReportOpenFailed(ex);
        }
    }

    private void OnEmitted(object? sender, LogEvent logEvent)
    {
        if (!IsPaused)
        {
            _pendingEvents.Enqueue(logEvent);
        }
    }

    private void Flush()
    {
        DrainPending(MaxBatchPerTick);
    }

    private void DrainPending(int limit)
    {
        if (_pendingEvents.IsEmpty)
        {
            return;
        }

        for (var i = 0; i < limit; i++)
        {
            if (!_pendingEvents.TryDequeue(out var logEvent))
            {
                break;
            }

            AppendInternal(logEvent);
        }
    }

    private void AppendInternal(LogEvent logEvent)
    {
        _buffer.Enqueue(logEvent);
        while (_buffer.Count > Capacity)
        {
            _buffer.Dequeue();
        }

        var row = LocalizedLogEventRenderer.Render(logEvent, _diagnostics.Machine);
        if (PassesFilter(row))
        {
            Items.Add(row);
            while (Items.Count > Capacity)
            {
                Items.RemoveAt(0);
            }
        }
    }

    private void RebuildItems()
    {
        Items.Clear();
        foreach (var logEvent in _buffer)
        {
            var row = LocalizedLogEventRenderer.Render(logEvent, _diagnostics.Machine);
            if (PassesFilter(row))
            {
                Items.Add(row);
            }
        }
    }

    private bool PassesFilter(LogRowViewModel row)
    {
        if (row.Level < MinimumLevel)
        {
            return false;
        }

        if (!_sourceFilter.IsEnabled(row.SourceContext))
        {
            return false;
        }

        return string.IsNullOrEmpty(SearchText)
            || row.FullText.Contains(SearchText, StringComparison.OrdinalIgnoreCase);
    }

    private void OnInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MinimumLevel):
                RebuildItems();
                OnPropertyChanged(nameof(MinimumLevel));
                break;
            case nameof(IsPaused):
                OnPropertyChanged(nameof(IsPaused));
                OnPauseStateChanged();
                break;
            case nameof(AutoScroll):
                OnPropertyChanged(nameof(AutoScroll));
                break;
            case nameof(WrapText):
                OnPropertyChanged(nameof(WrapText));
                break;
            case nameof(SearchText):
                RebuildItems();
                OnPropertyChanged(nameof(SearchText));
                break;
            case nameof(SourceFilterText):
                _sourceFilter.SetFilter(_inner.SourceFilterText);
                RebuildItems();
                OnPropertyChanged(nameof(SourceFilterText));
                break;
        }
    }

    private void OnPauseStateChanged()
    {
        OnPropertyChanged(nameof(PauseCaption));
        OnPropertyChanged(nameof(PauseTooltip));
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        OnPauseStateChanged();
        RebuildItems();
    }
}
