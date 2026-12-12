namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanTipsViewModel : ObservableObject
{
    private static readonly ScanTip[] Tips =
    [
        new(
            Strings.Scan_Tips_Tip1Title,
            Strings.Scan_Tips_Tip1Text),
        new(
            Strings.Scan_Tips_Tip2Title,
            Strings.Scan_Tips_Tip2Text),
        new(
            Strings.Scan_Tips_Tip3Title,
            Strings.Scan_Tips_Tip3Text),
    ];

    private readonly ISettingsStore _settings;
    private readonly Func<bool> _welcomeVisible;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVisible))]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyPropertyChangedFor(nameof(Text))]
    [NotifyPropertyChangedFor(nameof(Counter))]
    private ScanTip? _current;

    public bool IsVisible => Current is not null;

    public string Title => Current?.Title ?? string.Empty;

    public string Text => Current?.Text ?? string.Empty;

    public string Counter => Current is null ? string.Empty : Strings.Format_Scan_Tips_Counter(Array.IndexOf(Tips, Current) + 1, Tips.Length);

    public ScanTipsViewModel(ISettingsStore settings, Func<bool> welcomeVisible)
    {
        _settings = settings;
        _welcomeVisible = welcomeVisible;
    }

    internal void OnScanCompleted()
    {
        if (Current is not null || _welcomeVisible())
        {
            return;
        }

        var shown = Math.Max(0, _settings.GetInt(SettingsKeys.ScanTipsShown, AppDefaults.ScanTipsShownDefault));

        if (shown >= Tips.Length)
        {
            return;
        }

        _settings.SetInt(SettingsKeys.ScanTipsShown, shown + 1);
        Current = Tips[shown];
    }

    internal void ShowForAutomation(int index)
    {
        Current = Tips[index];
    }

    [RelayCommand]
    private void Dismiss()
    {
        Current = null;
    }
}
