namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed class SettingsResetField : ObservableObject
{
    private readonly Func<string> _labelProvider;
    private readonly Func<string> _defaultTextProvider;
    private readonly Func<bool> _isDefault;
    private readonly Action _apply;

    public SettingsResetField(
        string key,
        string label,
        string defaultText,
        Func<bool> isDefault,
        Action apply,
        Action<SettingsResetField> onReset)
        : this(key, () => label, () => defaultText, isDefault, apply, onReset)
    {
    }

    public SettingsResetField(
        string key,
        Func<string> labelProvider,
        Func<string> defaultTextProvider,
        Func<bool> isDefault,
        Action apply,
        Action<SettingsResetField> onReset)
    {
        ArgumentNullException.ThrowIfNull(labelProvider);
        ArgumentNullException.ThrowIfNull(defaultTextProvider);
        ArgumentNullException.ThrowIfNull(isDefault);
        ArgumentNullException.ThrowIfNull(apply);
        ArgumentNullException.ThrowIfNull(onReset);

        Key = key;
        _labelProvider = labelProvider;
        _defaultTextProvider = defaultTextProvider;
        _isDefault = isDefault;
        _apply = apply;

        ResetCommand = new RelayCommand(() => onReset(this), () => !_isDefault());
    }

    public string Key { get; }

    public string Label => _labelProvider();

    public string DefaultText => _defaultTextProvider();

    public IRelayCommand ResetCommand { get; }

    public bool IsDefault => _isDefault();

    public string Hint => LocalizationSource.Instance.Format("Settings.Reset.FieldHint", DefaultText);

    public string AutomationName => LocalizationSource.Instance.Format("Settings.Reset.FieldAutomation", Label);

    public void Apply()
    {
        _apply();
    }

    public void RefreshAvailability()
    {
        ResetCommand.NotifyCanExecuteChanged();
    }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(DefaultText));
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(AutomationName));
    }
}
