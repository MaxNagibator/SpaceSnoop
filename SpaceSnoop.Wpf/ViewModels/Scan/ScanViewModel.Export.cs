using SpaceSnoop.Core.Export;
using System.IO;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanViewModel
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenPickerCommand))]
    private bool _isExporting;

    [ObservableProperty]
    private int _exportProgressPercent;

    [ObservableProperty]
    private string _exportProgressText = string.Empty;

    private CancellationTokenSource? _exportCancellation;

    private bool CanExportFullScan()
    {
        return HasResult && CurrentRoot is not null && !IsBusy;
    }

    [RelayCommand(CanExecute = nameof(CanExportFullScan))]
    private async Task ExportFullScanAsync()
    {
        if (CurrentRoot is not { } root)
        {
            return;
        }

        var total = root.TotalFileCount + root.TotalDirectoryCount;
        var options = new ScanExportOptions(ScanExport.DefaultDepth, LastScanParallelism > 1, LastScanParallelism, LastScanNotes.Engine);
        var notes = ScanExportNotes.From(
            LastScanNotes.ExtraNameBytes,
            LastScanNotes.DroppedObjects,
            LastScanNotes.DroppedBytes,
            LastScanNotes.UnknownSizeFiles,
            LastScanNotes.PartialRecords);

        string? path = null;
        CancellationTokenSource? cancellation = null;
        try
        {
            path = _filePicker.SaveFile(
                new("Сохранить скан", "JSON (*.json)|*.json")
                {
                    DefaultExtension = ".json",
                    FileName = FullScanExport.CreateFileName(root.AbsolutePath),
                });

            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            path = Path.GetFullPath(path);
            var cancellationSource = new CancellationTokenSource();
            cancellation = cancellationSource;
            _exportCancellation = cancellationSource;
            ExportProgressPercent = 0;
            ExportProgressText = $"Подготовка {total:N0} записей";
            StatusCaption = $"Сохранение полного скана: {ExportProgressText}";
            IsExporting = true;

            var progress = new Progress<int>(completed =>
            {
                ExportProgressPercent = total == 0 ? 100 : (int)Math.Min(100L, completed * 100L / total);
                ExportProgressText = $"Обработано {completed:N0} из {total:N0}";
            });

            await Task.Run(
                () => FullScanExport.SaveFile(path, root, options, AppInfo.Version, notes, progress, cancellationSource.Token,
                    (exception, temporary) => _logger.ScanExportTemporaryFileCleanupFailed(exception, temporary)),
                cancellationSource.Token);

            ExportProgressPercent = 100;
            ExportProgressText = $"Сохранено: {root.TotalFileCount:N0} файлов, {root.TotalDirectoryCount:N0} каталогов";
            _logger.ScanExportCompleted(path, root.TotalFileCount, root.TotalDirectoryCount);
            _notifier.Notify($"Скан сохранён: {Path.GetFileName(path)} · {root.TotalFileCount:N0} файлов", StatusSeverity.Success);
        }
        catch (OperationCanceledException)
        {
            _notifier.Notify("Экспорт скана отменён");
        }
        catch (Exception exception)
        {
            _logger.ScanExportFailed(exception, path ?? string.Empty);
            _dialogs.Error("Экспорт сканирования", exception.Message);
        }
        finally
        {
            cancellation?.Dispose();
            _exportCancellation = null;

            if (IsExporting)
            {
                StatusCaption = null;
                IsExporting = false;
            }
        }
    }

    private bool CanCancelFullScanExport()
    {
        return IsExporting;
    }

    [RelayCommand(CanExecute = nameof(CanCancelFullScanExport))]
    private void CancelFullScanExport()
    {
        _exportCancellation?.Cancel();
    }

    partial void OnIsExportingChanged(bool value)
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(CancelCommand));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(ProgressValue));
        CancelFullScanExportCommand.NotifyCanExecuteChanged();
        ExportFullScanCommand.NotifyCanExecuteChanged();
        StartCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
        RescanCancelledCommand.NotifyCanExecuteChanged();
        Marks.DeleteMarkedCommand.NotifyCanExecuteChanged();
        Duplicates.NotifyScanStateChanged();
    }

    partial void OnExportProgressPercentChanged(int value)
    {
        if (IsExporting)
        {
            OnPropertyChanged(nameof(IsIndeterminate));
            OnPropertyChanged(nameof(ProgressValue));
        }
    }

    partial void OnExportProgressTextChanged(string value)
    {
        if (IsExporting)
        {
            StatusCaption = string.IsNullOrEmpty(value)
                ? "Сохранение полного скана"
                : $"Сохранение полного скана: {value}";
        }
    }
}
