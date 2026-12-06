using KeepShell.Services;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class RescanPrompt(IDialogService dialogs, ScanPreferences preferences)
{
    internal static readonly ConfirmChoice StopAsking = new(Strings.Scan_Rescan_StopAsking, ConfirmChoiceKind.Secondary);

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

        if (ReferenceEquals(dialog.Chosen, StopAsking))
        {
            preferences.ConfirmRescan = false;
        }

        return true;
    }

    internal static ConfirmDialogViewModel BuildConfirm(string path)
    {
        return new(
            Strings.Scan_Rescan_Title,
            PackIconLucideKind.RefreshCw,
            [
                Strings.Scan_Rescan_Line1,
                Strings.Scan_Rescan_Line2,
            ],
            [
                new(Strings.Scan_Rescan_Cancel, ConfirmChoiceKind.Dismissive),
                StopAsking,
                new(Strings.Scan_Rescan_Confirm, ConfirmChoiceKind.Primary),
            ])
        {
            Summary = path,
            Warning = Strings.Scan_Rescan_Warning,
        };
    }
}
