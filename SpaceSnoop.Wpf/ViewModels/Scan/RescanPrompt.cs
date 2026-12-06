using KeepShell.Services;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class RescanPrompt(IDialogService dialogs, ScanPreferences preferences)
{
    internal static ConfirmChoice StopAsking =>
        new(LocalizationSource.Instance.Get("Scan.Rescan.StopAsking"), ConfirmChoiceKind.Secondary);

    public bool ShouldAsk(IEnumerable<ScanNodeViewModel> roots, string path, bool marksPresent)
    {
        return preferences.ReleaseBeforeRescan
            && preferences.ConfirmRescan
            && !string.IsNullOrWhiteSpace(path)
            && ScanTreeEditor.HasReleasableRoot(roots, path, marksPresent);
    }

    public async Task<bool> ConfirmAsync(IEnumerable<ScanNodeViewModel> roots, string path, bool marksPresent)
    {
        if (!ShouldAsk(roots, path, marksPresent))
        {
            return true;
        }

        var dialog = BuildConfirm(path);

        if (!await dialogs.ShowAsync(dialog))
        {
            return false;
        }

        if (dialog.Chosen?.Kind == ConfirmChoiceKind.Secondary)
        {
            preferences.ConfirmRescan = false;
        }

        return true;
    }

    internal static ConfirmDialogViewModel BuildConfirm(string path)
    {
        return new(
            LocalizationSource.Instance.Get("Scan.Rescan.Title"),
            PackIconLucideKind.RefreshCw,
            [
                LocalizationSource.Instance.Get("Scan.Rescan.Line1"),
                LocalizationSource.Instance.Get("Scan.Rescan.Line2"),
            ],
            [
                new(LocalizationSource.Instance.Get("Scan.Rescan.Cancel"), ConfirmChoiceKind.Dismissive),
                StopAsking,
                new(LocalizationSource.Instance.Get("Scan.Rescan.Confirm"), ConfirmChoiceKind.Primary),
            ])
        {
            Summary = path,
            Warning = LocalizationSource.Instance.Get("Scan.Rescan.Warning"),
        };
    }
}
