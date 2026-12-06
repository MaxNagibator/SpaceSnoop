using KeepShell.Services;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed class AdminRestartPrompt(IDialogService dialogs, ToastNotifier notifier, Func<int> markedCount, Func<bool> restart)
{
    public static string RefusedMessage => Strings.Scan_AdminRestart_Refused;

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
        return new(
            Strings.Scan_AdminRestart_Title,
            PackIconLucideKind.ShieldAlert,
            [
                Strings.Scan_AdminRestart_Line1,
                Strings.Scan_AdminRestart_Line2,
            ],
            [
                new(Strings.Scan_AdminRestart_Cancel, ConfirmChoiceKind.Dismissive),
                new(Strings.ThemeUpdate_RestartButton, ConfirmChoiceKind.Destructive),
            ])
        {
            Warning =
                Strings.Format_Scan_AdminRestart_Warning(Plural.Format(marked, Strings.Scan_AdminRestart_MarkedWord), Plural.Word(marked, Strings.Scan_AdminRestart_WillNotRecycleWord)),
        };
    }
}
