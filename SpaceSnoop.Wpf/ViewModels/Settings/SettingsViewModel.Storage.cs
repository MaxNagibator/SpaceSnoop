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
        var place = useAppData ? Strings.Settings_Storage_PlaceAppData : Strings.Settings_Storage_PlacePortable;

        var migrate = new ConfirmChoice(Strings.Settings_Storage_MoveFiles, ConfirmChoiceKind.Primary);

        var confirm = new ConfirmDialogViewModel(
            Strings.Settings_Storage_Title,
            PackIconLucideKind.HardDrive,
            [
                new ConfirmTextLine(Strings.Format_Settings_Storage_ConfirmLine1(place)),
                new ConfirmTextLine(destination, ConfirmTextTone.Muted),
                new ConfirmGapLine(),
                new ConfirmTextLine(Strings.Settings_Storage_ConfirmLine2),
                new ConfirmTextLine(Strings.Settings_Storage_ConfirmLine3),
            ],
            [
                new(Strings.Settings_Storage_Cancel, ConfirmChoiceKind.Dismissive),
                new(Strings.Settings_Storage_KeepFiles, ConfirmChoiceKind.Secondary),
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
            _dialogs.Error(Strings.Settings_Storage_Title, Strings.Format_Settings_Storage_MoveError(Environment.NewLine, exception.Message));

            return;
        }

        _settings.DiscardPending();
        _settings.Close();

        if (Updater.Pending is null)
        {
            var executable = Environment.ProcessPath;

            if (string.IsNullOrEmpty(executable) || !_shell.Start(executable))
            {
                _dialogs.Error(Strings.Settings_Storage_Title, Strings.Settings_Storage_RestartError);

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
