using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Sync;

public static class SyncOptions
{
    private static IReadOnlyList<SegmentOption> _modes = Subscribe(BuildModes, value => _modes = value);
    private static IReadOnlyList<SegmentOption> _winners = Subscribe(BuildWinners, value => _winners = value);

    public static IReadOnlyList<SegmentOption> Modes => _modes;

    public static IReadOnlyList<SegmentOption> Winners => _winners;

    private static IReadOnlyList<SegmentOption> Subscribe(
        Func<IReadOnlyList<SegmentOption>> factory,
        Action<IReadOnlyList<SegmentOption>> assign)
    {
        LocalizationSource.Instance.LanguageChanged += (_, _) => assign(factory());
        return factory();
    }

    private static SegmentOption[] BuildModes()
    {
        return
        [
            new(
                PackIconLucideKind.ArrowRight,
                LocalizationSource.Instance.Get("Sync.Options.ModeLeftToRight"),
                LocalizationSource.Instance.Get("Sync.Options.ModeLeftToRightTip")),
            new(
                PackIconLucideKind.ArrowLeft,
                LocalizationSource.Instance.Get("Sync.Options.ModeRightToLeft"),
                LocalizationSource.Instance.Get("Sync.Options.ModeRightToLeftTip")),
            new(
                PackIconLucideKind.ArrowRightLeft,
                LocalizationSource.Instance.Get("Sync.Options.ModeBidirectional"),
                LocalizationSource.Instance.Get("Sync.Options.ModeBidirectionalTip")),
        ];
    }

    private static SegmentOption[] BuildWinners()
    {
        return
        [
            new(
                PackIconLucideKind.Clock,
                LocalizationSource.Instance.Get("Sync.Options.WinnerNewest"),
                LocalizationSource.Instance.Get("Sync.Options.WinnerNewestTip")),
            new(
                PackIconLucideKind.ArrowLeftToLine,
                LocalizationSource.Instance.Get("Sync.Options.WinnerLeft"),
                LocalizationSource.Instance.Get("Sync.Options.WinnerLeftTip")),
            new(
                PackIconLucideKind.ArrowRightToLine,
                LocalizationSource.Instance.Get("Sync.Options.WinnerRight"),
                LocalizationSource.Instance.Get("Sync.Options.WinnerRightTip")),
        ];
    }
}
