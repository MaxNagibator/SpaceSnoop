using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Docker;

public sealed partial class DockerViewModel
{
    [RelayCommand]
    private Task PruneBuildCacheAsync()
    {
        return ConfirmCleanupAsync(
            LocalizationSource.Instance.Get("Docker.Prune.BuildCacheTitle"),
            PackIconLucideKind.Hammer,
            [
                LocalizationSource.Instance.Get("Docker.Prune.BuildCacheLine1"),
                LocalizationSource.Instance.Get("Docker.Prune.BuildCacheLine2"),
            ],
            LocalizationSource.Instance.Get("Docker.Prune.BuildCacheAction"),
            () => RunCleanupAsync(DockerCleanupTarget.BuildCache, LocalizationSource.Instance.Get("Docker.Prune.BuildCacheStatus")));
    }

    [RelayCommand]
    private Task PruneDanglingImagesAsync()
    {
        return ConfirmCleanupAsync(
            LocalizationSource.Instance.Get("Docker.Prune.DanglingTitle"),
            PackIconLucideKind.Image,
            [
                LocalizationSource.Instance.Get("Docker.Prune.DanglingLine1"),
                LocalizationSource.Instance.Get("Docker.Prune.DanglingLine2"),
            ],
            LocalizationSource.Instance.Get("Docker.Prune.ImagesAction"),
            () => RunCleanupAsync(DockerCleanupTarget.DanglingImages, LocalizationSource.Instance.Get("Docker.Prune.DanglingStatus")));
    }

    [RelayCommand]
    private Task PruneStoppedContainersAsync()
    {
        return ConfirmCleanupAsync(
            LocalizationSource.Instance.Get("Docker.Prune.ContainersTitle"),
            PackIconLucideKind.Box,
            [
                LocalizationSource.Instance.Get("Docker.Prune.ContainersLine1"),
                LocalizationSource.Instance.Get("Docker.Prune.ContainersLine2"),
            ],
            LocalizationSource.Instance.Get("Docker.Prune.ContainersAction"),
            () => RunCleanupAsync(DockerCleanupTarget.StoppedContainers, LocalizationSource.Instance.Get("Docker.Prune.ContainersStatus")));
    }

    [RelayCommand]
    private Task PruneUnusedImagesAsync()
    {
        return ConfirmCleanupAsync(
            LocalizationSource.Instance.Get("Docker.Prune.UnusedImagesTitle"),
            PackIconLucideKind.Trash2,
            [
                LocalizationSource.Instance.Get("Docker.Prune.UnusedImagesLine1"),
                LocalizationSource.Instance.Get("Docker.Prune.UnusedImagesLine2"),
            ],
            LocalizationSource.Instance.Get("Docker.Prune.ImagesAction"),
            () => RunCleanupAsync(DockerCleanupTarget.UnusedImages, LocalizationSource.Instance.Get("Docker.Prune.UnusedImagesStatus")));
    }

    [RelayCommand]
    private Task PruneVolumesAsync()
    {
        var allUnused = PruneAllVolumes;

        var scope = LocalizationSource.Instance.Get(
            allUnused ? "Docker.Prune.VolumesAllLine" : "Docker.Prune.VolumesAnonLine");

        return ConfirmCleanupAsync(
            LocalizationSource.Instance.Get("Docker.Prune.VolumesTitle"),
            PackIconLucideKind.Database,
            [scope, LocalizationSource.Instance.Get("Docker.Prune.VolumesLine2")],
            LocalizationSource.Instance.Get("Docker.Prune.VolumesAction"),
            () => RunCleanupAsync(DockerCleanupTarget.UnusedVolumes, LocalizationSource.Instance.Get("Docker.Prune.VolumesStatus"), allUnused));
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
                new(LocalizationSource.Instance.Get("Cleanup.Confirm.Cancel"), ConfirmChoiceKind.Dismissive),
                new(action, ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = LocalizationSource.Instance.Get("Docker.Prune.Warning"),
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
            _uiDispatcher.Invoke(() => _dialogs.Info(
                title,
                string.IsNullOrWhiteSpace(result) ? LocalizationSource.Instance.Get("Docker.Prune.NothingToFree") : result));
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
