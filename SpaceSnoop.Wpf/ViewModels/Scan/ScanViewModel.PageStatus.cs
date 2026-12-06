using System.ComponentModel;
using System.Windows.Input;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanViewModel
{
    public string PageTitle => LocalizationSource.Instance.Get("Scan.PageTitle");

    public string PageDescription => LocalizationSource.Instance.Get("Scan.PageDescription");

    public bool IsIndeterminate => IsExporting ? ExportProgressPercent == 0 : Progress.IsIndeterminate;

    public double ProgressValue => IsExporting ? ExportProgressPercent / 100.0 : Progress.ProgressValue;

    public double ProgressMax => Progress.ProgressMax;

    public ICommand CancelCommand => IsExporting ? CancelFullScanExportCommand : StopCommand;

    private void OnProgressPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IsIndeterminate) or nameof(ProgressValue))
        {
            OnPropertyChanged(e.PropertyName);
        }
    }
}
