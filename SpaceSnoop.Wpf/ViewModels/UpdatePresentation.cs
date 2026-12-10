using KeepShell.Updates;
using KeepShell.Updates.Wpf;
using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels;

internal static class UpdatePresentation
{
    public static Version DisplayVersion(Version version) => new(version.Major, version.Minor, Math.Max(0, version.Build));

    public static string FormatStoredVersion(string storedVersion) =>
        UpdateVersioning.TryParseTag(storedVersion, out var version) ? DisplayVersion(version).ToString() : storedVersion;

    public static UpdateDetailsDialogViewModel CreateDetails(UpdateCandidate candidate, Version currentVersion, bool isReadyToApply = false) =>
        UpdateDetailsDialogViewModel.ForCandidate(
            candidate with { TagName = DisplayVersion(candidate.Version).ToString() },
            DisplayVersion(currentVersion),
            UpdateDeliveryMode.SingleFileSwap,
            isReadyToApply);

    public static ConfirmDialogViewModel ConfirmReady(PendingUpdate pending) =>
        new(
            Strings.UpdateBanner_ConfirmTitle,
            PackIconLucideKind.Download,
            [
                new ConfirmTextLine(Strings.Format_UpdateBanner_ConfirmReadyLine(FormatStoredVersion(pending.Version))),
                new ConfirmTextLine(Strings.UpdateBanner_ConfirmRestartLine),
            ],
            [
                new(Strings.UpdateBanner_ConfirmNotNow, ConfirmChoiceKind.Dismissive),
                new(Strings.Settings_Update_ActionInstallNow, ConfirmChoiceKind.Primary),
            ]);
}
