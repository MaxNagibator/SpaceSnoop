namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanTipsViewModel : ObservableObject
{
    private static readonly (string TitleKey, string TextKey)[] TipKeys =
    [
        ("Scan.Tips.Tip1Title", "Scan.Tips.Tip1Text"),
        ("Scan.Tips.Tip2Title", "Scan.Tips.Tip2Text"),
        ("Scan.Tips.Tip3Title", "Scan.Tips.Tip3Text"),
    ];

    private readonly ISettingsStore _settings;
    private readonly Func<bool> _welcomeVisible;
    private int _currentIndex = -1;

    public bool IsVisible => _currentIndex >= 0;

    public ScanTip? Current => _currentIndex >= 0
        ? new(
            LocalizationSource.Instance.Get(TipKeys[_currentIndex].TitleKey),
            LocalizationSource.Instance.Get(TipKeys[_currentIndex].TextKey))
        : null;

    public string Title => _currentIndex >= 0 ? LocalizationSource.Instance.Get(TipKeys[_currentIndex].TitleKey) : string.Empty;

    public string Text => _currentIndex >= 0 ? LocalizationSource.Instance.Get(TipKeys[_currentIndex].TextKey) : string.Empty;

    public string Counter => _currentIndex < 0
        ? string.Empty
        : LocalizationSource.Instance.Format("Scan.Tips.Counter", _currentIndex + 1, TipKeys.Length);

    public ScanTipsViewModel(ISettingsStore settings, Func<bool> welcomeVisible)
    {
        _settings = settings;
        _welcomeVisible = welcomeVisible;
        LocalizationSource.Instance.SubscribeWeak(this, static vm => vm.NotifyTipChanged());
    }

    internal void OnScanCompleted()
    {
        if (IsVisible || _welcomeVisible())
        {
            return;
        }

        var shown = Math.Max(0, _settings.GetInt(SettingsKeys.ScanTipsShown, AppDefaults.ScanTipsShownDefault));

        if (shown >= TipKeys.Length)
        {
            return;
        }

        _settings.SetInt(SettingsKeys.ScanTipsShown, shown + 1);
        _currentIndex = shown;
        NotifyTipChanged();
    }

    internal void ShowForAutomation(int index)
    {
        _currentIndex = index;
        NotifyTipChanged();
    }

    [RelayCommand]
    private void Dismiss()
    {
        _currentIndex = -1;
        NotifyTipChanged();
    }

    private void NotifyTipChanged()
    {
        OnPropertyChanged(nameof(Current));
        OnPropertyChanged(nameof(IsVisible));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Counter));
    }
}
