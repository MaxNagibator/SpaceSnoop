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

    public override string Title => Strings.Dialog_Duplicate_Title;

    public string ActionText => Strings.Dialog_Duplicate_Action;

    public string RootPath { get; }

    public string ThresholdText { get; }

    public string PlanText { get; }

    public string FateText => Strings.Dialog_Duplicate_Fate;

    public DuplicateReport? Report { get; private set; }

    public bool IsIndeterminate => true;

    protected override string RunningStatus => Strings.Dialog_Duplicate_Running;

    protected override bool CloseResult => Report is { Groups.Count: > 0 };

    protected override bool HasFailedItems => Report is { Errors.Count: > 0 };

    public DuplicateProgressDialogViewModel(DuplicateRequest request, DuplicateFinder finder, IUiDispatcher uiDispatcher, ILogger logger)
    {
        _request = request;
        _finder = finder;
        _logger = logger;
        _progressPoller = new(uiDispatcher, OnProgressTick);

        RootPath = request.Root.AbsolutePath;
        ThresholdText = Strings.Format_Dialog_Duplicate_Threshold(SizeFormatter.Format(request.Options.MinSize));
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
            return Strings.Format_Settings_Update_StatusFailed(failure.Message);
        }

        if (Cancelled)
        {
            return Strings.Dialog_Duplicate_Cancelled;
        }

        if (Report is not { } report)
        {
            return Strings.Dialog_Delete_ResultDone;
        }

        if (report.Groups.Count == 0)
        {
            return Strings.Format_Dialog_Duplicate_NoneFound(report.Examined.ToString("N0"));
        }

        var summary = Strings.Format_Dialog_Duplicate_Summary(report.Groups.Count.ToString("N0"), SizeFormatter.Format(report.ReclaimableBytes));

        return report.Errors.Count > 0
            ? Strings.Format_Dialog_Duplicate_DoneWithErrors(summary, report.Errors.Count.ToString("N0"))
            : Strings.Format_Dialog_Duplicate_DoneOk(summary);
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
