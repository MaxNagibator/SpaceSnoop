using KeepShell.Services;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class AdminRestartPrompt(IDialogService dialogs, ToastNotifier notifier, Func<int> markedCount, Func<bool> restart)
{
    public static string RefusedMessage => LocalizationSource.Instance.Get("Scan.AdminRestart.Refused");

    public async Task<bool> RunAsync()
    {
        var marked = markedCount();

        if (marked > 0 && !await dialogs.ShowAsync(BuildConfirm(marked)))
        {
            return false;
        }

        if (restart())
        {
            return true;
        }

        notifier.Notify(RefusedMessage, StatusSeverity.Warning);
        return false;
    }

    internal static ConfirmDialogViewModel BuildConfirm(int marked)
    {
        var items = LocalizationSource.Instance.PluralFormat(marked, "Scan.AdminRestart.MarkedWord");
        var verb = LocalizationSource.Instance.PluralWord(marked, "Scan.AdminRestart.WillNotRecycleWord");

        return new(
            LocalizationSource.Instance.Get("Scan.AdminRestart.Title"),
            PackIconLucideKind.ShieldAlert,
            [
                LocalizationSource.Instance.Get("Scan.AdminRestart.Line1"),
                LocalizationSource.Instance.Get("Scan.AdminRestart.Line2"),
            ],
            [
                new(LocalizationSource.Instance.Get("Scan.AdminRestart.Cancel"), ConfirmChoiceKind.Dismissive),
                new(LocalizationSource.Instance.Get("Scan.AdminRestart.Confirm"), ConfirmChoiceKind.Destructive),
            ])
        {
            Warning = LocalizationSource.Instance.Format("Scan.AdminRestart.Warning", items, verb),
        };
    }
}
