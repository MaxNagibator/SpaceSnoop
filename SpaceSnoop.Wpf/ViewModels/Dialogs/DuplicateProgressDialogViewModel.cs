namespace SpaceSnoop.Wpf.ViewModels.Dialogs;

public readonly record struct DuplicateRequest(
    DirectorySpace Root,
    DuplicateOptions Options,
    CancellationToken External = default);

public sealed class DuplicateProgressDialogViewModel : OperationDialogViewModelBase
{
    private readonly DuplicateRequest _request;
    private readonly DuplicateFinder _finder;
    private readonly ILogger _logger;
    private readonly OperationProgressState _progress = new();
    private readonly UiProgressPoller _progressPoller;

    public override string Title => LocalizationSource.Instance.Get("Dialog.Duplicate.Title");

    public string ActionText => LocalizationSource.Instance.Get("Dialog.Duplicate.Action");

    public string RootPath { get; }

    public string ThresholdText { get; }

    public string PlanText { get; }

    public string FateText => LocalizationSource.Instance.Get("Dialog.Duplicate.Fate");

    public DuplicateReport? Report { get; private set; }

    public bool IsIndeterminate => true;

    protected override string RunningStatus => LocalizationSource.Instance.Get("Dialog.Duplicate.Running");

    protected override bool CloseResult => Report is { Groups.Count: > 0 };

    protected override bool HasFailedItems => Report is { Errors.Count: > 0 };

    public DuplicateProgressDialogViewModel(DuplicateRequest request, DuplicateFinder finder, IUiDispatcher uiDispatcher, ILogger logger)
    {
        _request = request;
        _finder = finder;
        _logger = logger;
        _progressPoller = new(uiDispatcher, OnProgressTick);

        RootPath = request.Root.AbsolutePath;
        ThresholdText = LocalizationSource.Instance.Format("Dialog.Duplicate.Threshold", SizeFormatter.Format(request.Options.MinSize));
        PlanText = $"{RootPath} · {ThresholdText}";
    }

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, _request.External);

        _progress.Reset();

        await using (_progressPoller.StartScope())
        {
            Report = await _finder.FindAsync(_request.Root, _request.Options, _progress, linked.Token);
        }
    }

    protected override void OnStarting()
    {
        _logger.DuplicateSearchStarted(_request.Root.AbsolutePath, _request.Options.MinSize);
    }

    protected override void OnFinished()
    {
        if (Cancelled)
        {
            _logger.DuplicateSearchCancelled();
            return;
        }

        if (Failure is { } failure)
        {
            _logger.DuplicateSearchFailed(failure);
            return;
        }

        if (Report is { } report)
        {
            _logger.DuplicateSearchFinished(report.Groups.Count, report.ReclaimableBytes, report.Examined);
        }
    }

    protected override string BuildSummary()
    {
        if (Failure is { } failure)
        {
            return LocalizationSource.Instance.Format("Dialog.Cleanup.Error", failure.Message);
        }

        if (Cancelled)
        {
            return LocalizationSource.Instance.Get("Dialog.Duplicate.Cancelled");
        }

        if (Report is not { } report)
        {
            return LocalizationSource.Instance.Get("Dialog.Duplicate.Done");
        }

        if (report.Groups.Count == 0)
        {
            return LocalizationSource.Instance.Format("Dialog.Duplicate.NoneFound", $"{report.Examined:N0}");
        }

        var summary = LocalizationSource.Instance.Format("Dialog.Duplicate.Summary", $"{report.Groups.Count:N0}", SizeFormatter.Format(report.ReclaimableBytes));

        return report.Errors.Count > 0
            ? LocalizationSource.Instance.Format("Dialog.Duplicate.DoneWithErrors", summary, $"{report.Errors.Count:N0}")
            : LocalizationSource.Instance.Format("Dialog.Duplicate.DoneOk", summary);
    }

    private void OnProgressTick()
    {
        Apply(_progress.CreateSnapshot());
    }

    private void Apply(OperationProgress update)
    {
        if (IsFinished)
        {
            return;
        }

        CurrentPath = update.Current;
        CountText = $"{update.Completed:N0} · {SizeFormatter.Format(update.Bytes)}";
    }
}
