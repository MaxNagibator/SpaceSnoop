using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed partial class SettingsViewModel
{
    public string SettingsFilePath => _settings.FilePath;

    public string DataDirectory => AppStorage.DataDirectory;

    public bool StoreInAppData
    {
        get => AppStorage.UseAppData;
        set
        {
            if (value != AppStorage.UseAppData)
            {
                _ = ChangeStorageLocationAsync(value)
                    .ContinueWith(
                        task => _logger.StorageLocationChangeFailed(task.Exception!, AppStorage.DirectoryFor(value)),
                        CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted,
                        TaskScheduler.Default);
            }

            OnPropertyChanged();
        }
    }

    private async Task ChangeStorageLocationAsync(bool useAppData)
    {
        var source = AppStorage.DataDirectory;
        var destination = AppStorage.DirectoryFor(useAppData);
        var place = LocalizationSource.Instance.Get(useAppData ? "Settings.Storage.PlaceAppData" : "Settings.Storage.PlacePortable");

        var migrate = new ConfirmChoice(LocalizationSource.Instance.Get("Settings.Storage.MoveFiles"), ConfirmChoiceKind.Primary);

        var confirm = new ConfirmDialogViewModel(
            LocalizationSource.Instance.Get("Settings.Storage.Title"),
            PackIconLucideKind.HardDrive,
            [
                new ConfirmTextLine(LocalizationSource.Instance.Format("Settings.Storage.ConfirmLine1", place)),
                new ConfirmTextLine(destination, ConfirmTextTone.Muted),
                new ConfirmGapLine(),
                new ConfirmTextLine(LocalizationSource.Instance.Get("Settings.Storage.ConfirmLine2")),
                new ConfirmTextLine(LocalizationSource.Instance.Get("Settings.Storage.ConfirmLine3")),
            ],
            [
                new(LocalizationSource.Instance.Get("Settings.Storage.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Settings.Storage.KeepFiles"), ConfirmChoiceKind.Secondary),
                migrate,
            ]);

        if (!await _dialogs.ShowAsync(confirm))
        {
            return;
        }

        try
        {
            _settings.Flush();

            var migrateChosen = ReferenceEquals(confirm.Chosen, migrate);

            if (migrateChosen)
            {
                var left = AppStorage.Migrate(source, destination);

                if (left > 0)
                {
                    _logger.StorageSourceFilesLeft(left);
                }
            }

            AppStorage.SetUseAppData(useAppData, migrateChosen);
            _logger.StorageLocationChanged(destination);
        }
        catch (Exception exception)
        {
            _logger.StorageLocationChangeFailed(exception, destination);
            _dialogs.Error(
                LocalizationSource.Instance.Get("Settings.Storage.Title"),
                LocalizationSource.Instance.Format("Settings.Storage.MoveError", Environment.NewLine, exception.Message));

            return;
        }

        _settings.DiscardPending();
        _settings.Close();

        if (Updater.Pending is null)
        {
            var executable = Environment.ProcessPath;

            if (string.IsNullOrEmpty(executable) || !_shell.Start(executable))
            {
                _dialogs.Error(
                    LocalizationSource.Instance.Get("Settings.Storage.Title"),
                    LocalizationSource.Instance.Get("Settings.Storage.RestartError"));

                return;
            }
        }
        else
        {
            App.RequestRestartOnExit();
        }

        _lifetime.Shutdown();
    }

    [RelayCommand]
    private void OpenSettingsFile()
    {
        try
        {
            _settings.Flush();
        }
        catch (Exception exception)
        {
            _logger.SettingsFlushFailed(exception, SettingsFilePath);
        }

        _shell.Reveal(SettingsFilePath);
    }

    [RelayCommand]
    private void CopySettingsPath()
    {
        _clipboard.TrySetText(SettingsFilePath);
    }
}
