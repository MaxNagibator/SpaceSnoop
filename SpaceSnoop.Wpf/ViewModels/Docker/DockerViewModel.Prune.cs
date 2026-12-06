using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Docker;

public sealed partial class DockerViewModel
{
    [RelayCommand]
    private Task PruneBuildCacheAsync()
    {
        return ConfirmCleanupAsync(
            Strings.Docker_BuildCacheLabel,
            PackIconLucideKind.Hammer,
            [Strings.Docker_Prune_BuildCacheLine1, Strings.Docker_Prune_BuildCacheLine2],
            Strings.Docker_Prune_BuildCacheAction,
            () => RunCleanupAsync(DockerCleanupTarget.BuildCache, Strings.Docker_Prune_BuildCacheStatus));
    }

    [RelayCommand]
    private Task PruneDanglingImagesAsync()
    {
        return ConfirmCleanupAsync(
            Strings.Docker_Prune_DanglingTitle,
            PackIconLucideKind.Image,
            [Strings.Docker_Prune_DanglingLine1, Strings.Docker_Prune_DanglingLine2],
            Strings.Docker_Prune_ImagesAction,
            () => RunCleanupAsync(DockerCleanupTarget.DanglingImages, Strings.Docker_Prune_DanglingStatus));
    }

    [RelayCommand]
    private Task PruneStoppedContainersAsync()
    {
        return ConfirmCleanupAsync(
            Strings.Docker_ContainersLabel,
            PackIconLucideKind.Box,
            [Strings.Docker_Prune_ContainersLine1, Strings.Docker_Prune_ContainersLine2],
            Strings.Docker_Prune_ContainersAction,
            () => RunCleanupAsync(DockerCleanupTarget.StoppedContainers, Strings.Docker_Prune_ContainersStatus));
    }

    [RelayCommand]
    private Task PruneUnusedImagesAsync()
    {
        return ConfirmCleanupAsync(
            Strings.Docker_Prune_UnusedImagesTitle,
            PackIconLucideKind.Trash2,
            [Strings.Docker_Prune_UnusedImagesLine1, Strings.Docker_Prune_UnusedImagesLine2],
            Strings.Docker_Prune_ImagesAction,
            () => RunCleanupAsync(DockerCleanupTarget.UnusedImages, Strings.Docker_Prune_UnusedImagesStatus));
    }

    [RelayCommand]
    private Task PruneVolumesAsync()
    {
        var allUnused = PruneAllVolumes;

        var scope = allUnused
            ? Strings.Docker_Prune_VolumesAllLine
            : Strings.Docker_Prune_VolumesAnonLine;

        return ConfirmCleanupAsync(
            Strings.Docker_Prune_VolumesTitle,
            PackIconLucideKind.Database,
            [scope, Strings.Docker_Prune_VolumesLine2],
            Strings.Docker_Prune_VolumesAction,
            () => RunCleanupAsync(DockerCleanupTarget.UnusedVolumes, Strings.Docker_Prune_VolumesStatus, allUnused));
    }

    private async Task ConfirmCleanupAsync(
        string title,
        PackIconLucideKind iconKind,
        IReadOnlyList<string> lines,
        string action,
        Func<Task> run)
    {
        if (!CanRun)
        {
            return;
        }

        var confirm = new ConfirmDialogViewModel(
            title,
            iconKind,
            lines,
            [
                new(Strings.Settings_Storage_Cancel, ConfirmChoiceKind.Dismissive),
                new(action, ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = Strings.Docker_Prune_Warning,
        };

        if (!await _dialogs.ShowAsync(confirm))
        {
            return;
        }

        await run();
    }

    private async Task RunCleanupAsync(DockerCleanupTarget target, string title, bool allUnused = false)
    {
        if (!CanRun)
        {
            return;
        }

        IsBusy = true;
        StatusText = $"{title}…";
        try
        {
            _logger.DockerCleanupStarted(target.ToString());
            var result = await _docker.PruneAsync(target, allUnused, CancellationToken.None);
            _logger.DockerCleanupFinished(target.ToString(), Summarize(result));
            _uiDispatcher.Invoke(() => _dialogs.Info(title, string.IsNullOrWhiteSpace(result) ? Strings.Docker_Prune_NothingToFree : result));
        }
        catch (Exception ex)
        {
            _logger.DockerCleanupFailed(ex, target.ToString());
            _uiDispatcher.Invoke(() =>
            {
                _dialogs.Error(title, ex.Message);
                IsBusy = false;
            });

            return;
        }

        IsBusy = false;
        await RefreshAsync();
    }
}
