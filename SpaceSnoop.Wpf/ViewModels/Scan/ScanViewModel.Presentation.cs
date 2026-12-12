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
        ? Strings.Format_Scan_Presentation_StaleResult(root.AbsolutePath, OtherRootsSuffix, ScanTargetPath)
        : string.Empty;

    public string CancelledCaption => Strings.Format_Scan_Presentation_CancelledCaption(CancelledPath);

    public bool IsIncompleteUncTarget => UncPath.IsIncompleteUnc(SelectedDrive);

    public bool HasTarget => !string.IsNullOrWhiteSpace(SelectedDrive) && !IsIncompleteUncTarget;

    public string StartCaption
    {
        get
        {
            if (IsIncompleteUncTarget)
            {
                return Strings.Scan_Presentation_IncompleteUncShort;
            }

            return HasTarget
                ? Strings.Format_Scan_Presentation_ScanTarget(DriveItem.ShortName(SelectedDrive))
                : Strings.Scan_Presentation_PickTarget;
        }
    }

    private string OtherRootsSuffix => Roots.Count > 1 ? Strings.Format_Scan_Presentation_OtherRootsSuffix(Roots.Count - 1) : string.Empty;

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
            _uiDispatcher.Invoke(() => _dialogs.Warning(Strings.Shell_Nav_Scan, ScanTargetProbe.FormatTimeoutMessage(path)));
            return;
        }

        if (probe.Status != PathProbeStatus.Exists)
        {
            ScanWasCancelled = false;
            _uiDispatcher.Invoke(() => _dialogs.Warning(Strings.Shell_Nav_Scan, Strings.Format_Scan_Presentation_CancelledMissing(path)));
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
}
