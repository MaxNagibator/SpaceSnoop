using KeepShell.Updates;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels;

internal static class UpdatePresentation
{
    public static ConfirmDialogViewModel ConfirmReady(PendingUpdate pending) =>
        new(
            Strings.UpdateBanner_ConfirmTitle,
            PackIconLucideKind.Download,
            [
                new ConfirmTextLine(Strings.Format_UpdateBanner_ConfirmReadyLine(UpdateVersioning.FormatForDisplay(pending.Version))),
                new ConfirmTextLine(Strings.UpdateBanner_ConfirmRestartLine),
            ],
            [
                new(Strings.UpdateBanner_ConfirmNotNow, ConfirmChoiceKind.Dismissive),
                new(Strings.Settings_Update_ActionInstallNow, ConfirmChoiceKind.Primary),
            ]);
}
