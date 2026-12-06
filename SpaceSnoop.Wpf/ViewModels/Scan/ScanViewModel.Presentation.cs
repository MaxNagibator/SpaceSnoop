namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CancelledCaption))]
    private string _cancelledPath = string.Empty;

    [ObservableProperty]
    private bool _cancelledReleasedPrevious;

    public bool TreeVisible => HasResult && ViewMode == ScanViewMode.Tree;

    public bool TreemapVisible => HasResult && ViewMode == ScanViewMode.Treemap;

    public bool DuplicatesVisible => HasResult && ViewMode == ScanViewMode.Duplicates;

    public bool ShowTargetPicker => !IsScanning && (!HasResult || IsPickerOpen);

    public bool ShowScanResult => !ShowTargetPicker;

    public bool ShowScanningState => !HasResult && IsScanning;

    public bool ShowSummary => HasResult && !IsScanning && !IsPickerOpen;

    public bool ShowStaleResult => IsScanning
        && HasResult
        && CurrentRoot is { } root
        && !string.IsNullOrWhiteSpace(ScanTargetPath)
        && !ScanTreeEditor.SamePath(root.AbsolutePath, ScanTargetPath);

    public string StaleResultCaption => CurrentRoot is { } root
        ? LocalizationSource.Instance.Format("Scan.Presentation.StaleResult", root.AbsolutePath, OtherRootsSuffix, ScanTargetPath)
        : string.Empty;

    public string CancelledCaption => LocalizationSource.Instance.Format("Scan.Presentation.CancelledCaption", CancelledPath);

    public bool IsIncompleteUncTarget => UncPath.IsIncompleteUnc(SelectedDrive);

    public bool HasTarget => !string.IsNullOrWhiteSpace(SelectedDrive) && !IsIncompleteUncTarget;

    public string StartCaption
    {
        get
        {
            if (IsIncompleteUncTarget)
            {
                return LocalizationSource.Instance.Get("Scan.Presentation.IncompleteUncShort");
            }

            return HasTarget
                ? LocalizationSource.Instance.Format("Scan.Presentation.ScanTarget", DriveItem.ShortName(SelectedDrive))
                : LocalizationSource.Instance.Get("Scan.Presentation.PickTarget");
        }
    }

    private string OtherRootsSuffix => Roots.Count > 1
        ? LocalizationSource.Instance.Format("Scan.Presentation.OtherRootsSuffix", Roots.Count - 1)
        : string.Empty;

    private bool CanRescanCancelled()
    {
        return !IsBusy && !_isPreparing && ScanWasCancelled && !string.IsNullOrWhiteSpace(CancelledPath);
    }

    [RelayCommand(CanExecute = nameof(CanRescanCancelled))]
    private async Task RescanCancelledAsync()
    {
        var path = CancelledPath;

        if (string.IsNullOrWhiteSpace(path) || _isPreparing)
        {
            return;
        }

        SetPreparing(true);
        PathProbeResult probe;

        try
        {
            probe = await ScanTargetProbe.CheckAsync(path, CancellationToken.None);
        }
        finally
        {
            SetPreparing(false);
        }

        if (IsBusy || !ScanWasCancelled || !string.Equals(CancelledPath, path, StringComparison.Ordinal))
        {
            return;
        }

        if (probe.Status == PathProbeStatus.TimedOut)
        {
            _uiDispatcher.Invoke(() => _dialogs.Warning(LocalizationSource.Instance.Get("Scan.Title"), ScanTargetProbe.FormatTimeoutMessage(path)));
            return;
        }

        if (probe.Status != PathProbeStatus.Exists)
        {
            ScanWasCancelled = false;
            _uiDispatcher.Invoke(() => _dialogs.Warning(
                LocalizationSource.Instance.Get("Scan.Title"),
                LocalizationSource.Instance.Format("Scan.Presentation.CancelledMissing", path)));
            return;
        }

        SelectPathForAutomation(path);
        await ScanAfterRescanPromptAsync(path, true);
    }

    [RelayCommand]
    private void DismissCancelled()
    {
        ScanWasCancelled = false;
    }

    private void OnLanguageChanged()
    {
        var viewIndex = SelectedViewIndex;
        ViewModes = BuildViewModes(DuplicatesEnabled);
        if (viewIndex >= 0 && viewIndex < ViewModes.Count)
        {
            SelectedViewIndex = viewIndex;
        }

        OnPropertyChanged(nameof(SelectedViewIndex));
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        OnPropertyChanged(nameof(StartCaption));
        OnPropertyChanged(nameof(StaleResultCaption));
        OnPropertyChanged(nameof(CancelledCaption));
        OnPropertyChanged(nameof(ResetIgnoredCaption));

        foreach (var drive in Drives.Items)
        {
            drive.RefreshLanguage();
        }

        Sort.RefreshLanguage();
        Marks.RefreshLanguage();
        Summary.RefreshLanguage(CurrentRoot);
        Inspector.RefreshLanguage();
        Treemap.RefreshLanguage();
        Duplicates.RefreshLanguage();

        foreach (var root in Roots)
        {
            root.RefreshLanguage();
        }

        if (_selectedNodes.Count > 1)
        {
            SelectionSummaryText = LocalizationSource.Instance.Format("Scan.Presentation.SelectionSummary", Inspector.Title, Inspector.TotalSizeText);
            OnPropertyChanged(nameof(SelectionSummaryText));
        }
    }
}
