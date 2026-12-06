using KeepShell.Diagnostics;
using KeepShell.Services;
using MahApps.Metro.IconPacks;
using System.Collections.Immutable;
using System.ComponentModel;
using System.IO;

namespace SpaceSnoop.Wpf.ViewModels;

public sealed partial class DiagnosticsPageViewModel : ObservableObject, IPageHeader, IDisposable
{
    private readonly KeepShell.ViewModels.DiagnosticsViewModel _inner;

    private readonly PerformanceMonitor _monitor;

    private readonly DiagnosticsOptions _options;

    private readonly DiagnosticsCollector _collector;

    private readonly IClipboardService _clipboard;

    private readonly IDialogService _dialogs;

    private readonly ILogger<DiagnosticsPageViewModel> _logger;

    private bool _isActive;

    private string? _noticeKey;

    private string? _noticeDirect;

    public string PageTitle => LocalizationSource.Instance.Get("Diag.Page.Title");

    public string PageDescription => DiagnosticsText.PageDescription(_options);

    public IReadOnlyList<IDiagnosticsCard> Cards => _inner.Cards;

    public bool HasCards => _inner.HasCards;

    public bool HasHitches => _hitchRows.Length > 0;

    public bool RawPaths
    {
        get => _inner.RawPaths;
        set
        {
            if (_inner.RawPaths == value)
            {
                return;
            }

            _inner.RawPaths = value;
            OnPropertyChanged();
        }
    }

    public PerformanceChartWindow ChartWindow
    {
        get => _inner.Chart.Window;
        set
        {
            if (_inner.Chart.Window == value)
            {
                return;
            }

            _inner.Chart.Window = value;
            OnPropertyChanged();
            RefreshChart();
        }
    }

    public PerformanceChartData ChartData => _inner.Chart.Data;

    public double ChartHeight => _inner.Chart.ChartHeight;

    public double HitchThresholdMs => _options.HitchThresholdMs;

    public string DelayText => DiagnosticsText.Delay(_monitor.Snapshot);

    public string DelayHint => DiagnosticsText.DelayHint(_monitor.Snapshot);

    public bool IsHitch => _monitor.Snapshot.UiPeakMs >= _options.HitchThresholdMs;

    public string MemoryText => DiagnosticsText.Memory(_monitor.Snapshot);

    public string MemoryHint => DiagnosticsText.MemoryHint(_monitor.Snapshot);

    public string MemoryPeakText => DiagnosticsText.MemoryPeak(_monitor.Snapshot);

    public string ChildrenText => DiagnosticsText.Children(_monitor.Snapshot.Children);

    public string CollectionsText => DiagnosticsText.Collections(_monitor.Snapshot);

    public string CollectionsWindowText => DiagnosticsText.CollectionsWindow(_monitor.Snapshot);

    public string RuntimeText => DiagnosticsText.Runtime(_monitor.Snapshot);

    public string FrameText => DiagnosticsText.Frame(_monitor.Snapshot);

    public string FrameHint => DiagnosticsText.FrameHint(_monitor.Snapshot, _options.FrameSlowMs);

    public bool IsFrameSlow => _monitor.Snapshot.SlowFrameCount > 0;

    public string StartupText => DiagnosticsText.Startup(_monitor.Snapshot);

    public string StartupHint => DiagnosticsText.StartupHint(_monitor.Snapshot);

    public string WindowText => DiagnosticsText.Window(_monitor.Snapshot, _options);

    public string StaleText => DiagnosticsText.Stale(_monitor.Snapshot, _options);

    public string? Notice => _noticeDirect ?? (_noticeKey is null ? null : LocalizationSource.Instance.Get(_noticeKey));

    private PerformanceHitches _hitches = PerformanceHitches.Empty;

    private ImmutableArray<PerformanceHitchText> _hitchRows = [];

    public IReadOnlyList<PerformanceHitchText> Hitches => _hitchRows;

    public string HitchesCaption => DiagnosticsText.HitchesCaption(_hitches, _options);

    public string HitchesHint => DiagnosticsText.HitchesHint(_options);

    public string ChartVerdictText => DiagnosticsText.ChartVerdict(ChartData);

    public string ChartMemoryText => DiagnosticsText.ChartMemory(ChartData);

    public string ChartWindowText => DiagnosticsText.ChartWindow(ChartData, ChartWindow);

    public string ChartPhasesText => DiagnosticsText.ChartPhases(ChartData);

    public string ChartDescription => DiagnosticsText.ChartDescription(ChartData, _options);

    public string LegendTooltip => $"{LocalizationSource.Instance.Get("Ui.Diag.Chart.LegendTitle")}{Environment.NewLine}{ChartDescription}";

    public DiagnosticsPageViewModel(
        KeepShell.ViewModels.DiagnosticsViewModel inner,
        PerformanceMonitor monitor,
        DiagnosticsOptions options,
        DiagnosticsCollector collector,
        IClipboardService clipboard,
        IDialogService dialogs,
        ILogger<DiagnosticsPageViewModel> logger)
    {
        _inner = inner;
        _monitor = monitor;
        _options = options;
        _collector = collector;
        _clipboard = clipboard;
        _dialogs = dialogs;
        _logger = logger;

        _monitor.Updated += OnMonitorUpdated;
        _inner.PropertyChanged += OnInnerPropertyChanged;
        _inner.Chart.PropertyChanged += OnChartPropertyChanged;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.OnLanguageChanged());

        RefreshHitches();
    }

    public void SetPageActive(bool active)
    {
        _isActive = active;
        _inner.SetPageActive(active);

        if (active)
        {
            RefreshMetrics();
            RefreshHitches();
            RefreshChart();
        }
    }

    [RelayCommand]
    private void Reset()
    {
        _monitor.Reset();
        _inner.Chart.Refresh();
        _noticeDirect = null;
        _noticeKey = "Diag.Status.Reset";
        OnPropertyChanged(nameof(Notice));
        RefreshMetrics();
        RefreshHitches();
        RefreshChart();
    }

    [RelayCommand]
    private void CopySummary()
    {
        var text = DiagnosticsText.BuildSummaryText(_monitor.Snapshot, _options, Cards);
        var copied = _clipboard.TrySetText(text);
        _noticeDirect = null;
        _noticeKey = copied ? "Diag.Status.Copied" : "Diag.Status.CopyBusy";
        OnPropertyChanged(nameof(Notice));
    }

    [RelayCommand]
    private async Task SaveBundleAsync()
    {
        var raw = RawPaths;
        var pathNote = LocalizationSource.Instance.Get(raw ? "Diag.Bundle.PathsRawNote" : "Diag.Bundle.PathsRedactedNote");

        var confirm = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("Diag.Bundle.Title"),
            PackIconLucideKind.Package,
            [
                new ConfirmTextLine(LocalizationSource.Instance.Get("Diag.Bundle.ConfirmQuestion")),
                new ConfirmTextLine(pathNote, ConfirmTextTone.Muted),
            ],
            [
                new(LocalizationSource.Instance.Get("Ui.Schedule.Card.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Ui.Diag.SaveBundle"), ConfirmChoiceKind.Primary),
            ]);

        if (!await _dialogs.ShowAsync(confirm).ConfigureAwait(true))
        {
            return;
        }

        try
        {
            var bundle = _collector.Build(raw);
            var path = _collector.Save(bundle);
            _noticeKey = null;
            _noticeDirect = $"{LocalizationSource.Instance.Get("Diag.Bundle.SavedNotice")}: {path}";
            OnPropertyChanged(nameof(Notice));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _logger.DiagnosticsBundleSaveFailed(exception, _options.BundleDirectory);
            _noticeDirect = null;
            _noticeKey = "Diag.Bundle.FailedNotice";
            OnPropertyChanged(nameof(Notice));
        }
    }

    public void Dispose()
    {
        _monitor.Updated -= OnMonitorUpdated;
        _inner.PropertyChanged -= OnInnerPropertyChanged;
        _inner.Chart.PropertyChanged -= OnChartPropertyChanged;
        _inner.Dispose();
    }

    private void OnMonitorUpdated(object? sender, EventArgs e)
    {
        if (!_isActive)
        {
            return;
        }

        RefreshMetrics();
        RefreshHitches();
    }

    private void OnInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(RawPaths))
        {
            OnPropertyChanged(nameof(RawPaths));
        }
        else if (e.PropertyName is nameof(Cards) or nameof(HasCards))
        {
            OnPropertyChanged(nameof(Cards));
            OnPropertyChanged(nameof(HasCards));
        }
    }

    private void OnChartPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshChart();
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        OnPropertyChanged(nameof(Notice));
        OnPropertyChanged(nameof(LegendTooltip));
        RefreshMetrics();
        RefreshHitches();
        RefreshChart();
    }

    private void RefreshMetrics()
    {
        OnPropertyChanged(nameof(DelayText));
        OnPropertyChanged(nameof(DelayHint));
        OnPropertyChanged(nameof(IsHitch));
        OnPropertyChanged(nameof(MemoryText));
        OnPropertyChanged(nameof(MemoryHint));
        OnPropertyChanged(nameof(MemoryPeakText));
        OnPropertyChanged(nameof(ChildrenText));
        OnPropertyChanged(nameof(CollectionsText));
        OnPropertyChanged(nameof(CollectionsWindowText));
        OnPropertyChanged(nameof(RuntimeText));
        OnPropertyChanged(nameof(FrameText));
        OnPropertyChanged(nameof(FrameHint));
        OnPropertyChanged(nameof(IsFrameSlow));
        OnPropertyChanged(nameof(StartupText));
        OnPropertyChanged(nameof(StartupHint));
        OnPropertyChanged(nameof(WindowText));
        OnPropertyChanged(nameof(StaleText));
    }

    private void RefreshHitches()
    {
        _hitches = _monitor.CaptureHitches(_options.HitchThresholdMs, _options.HitchRowsMax);
        _hitchRows = [.. _hitches.Rows.Select(DiagnosticsText.FormatHitch)];
        OnPropertyChanged(nameof(Hitches));
        OnPropertyChanged(nameof(HasHitches));
        OnPropertyChanged(nameof(HitchesCaption));
        OnPropertyChanged(nameof(HitchesHint));
    }

    private void RefreshChart()
    {
        OnPropertyChanged(nameof(ChartWindow));
        OnPropertyChanged(nameof(ChartData));
        OnPropertyChanged(nameof(ChartHeight));
        OnPropertyChanged(nameof(ChartVerdictText));
        OnPropertyChanged(nameof(ChartMemoryText));
        OnPropertyChanged(nameof(ChartWindowText));
        OnPropertyChanged(nameof(ChartPhasesText));
        OnPropertyChanged(nameof(ChartDescription));
        OnPropertyChanged(nameof(LegendTooltip));
    }
}
