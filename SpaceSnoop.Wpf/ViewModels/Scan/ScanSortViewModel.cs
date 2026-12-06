using System.Collections.ObjectModel;

namespace SpaceSnoop.Wpf.ViewModels.Scan;

public sealed partial class ScanSortViewModel : ObservableObject
{
    private readonly ISettingsStore _settings;
    private readonly Action _resort;

    private bool _suppressPersist;

    [ObservableProperty]
    private ScanSortOption? _selectedOption;

    [ObservableProperty]
    private bool _invert = AppDefaults.ScanSortInvertDefault;

    public ObservableCollection<ScanSortOption> Options { get; } =
    [
        new(() => LocalizationSource.Instance.Get("Scan.Sort.ByName"), ScanSortField.Name),
        new(() => LocalizationSource.Instance.Get("Scan.Sort.BySize"), ScanSortField.Size),
        new(() => LocalizationSource.Instance.Get("Scan.Sort.ByCreationDate"), ScanSortField.CreationDate),
        new(() => LocalizationSource.Instance.Get("Scan.Sort.ByLastAccess"), ScanSortField.LastAccessTime),
        new(() => LocalizationSource.Instance.Get("Scan.Sort.ByFileCount"), ScanSortField.FileCount),
    ];

    internal void RefreshLanguage()
    {
        foreach (var option in Options)
        {
            option.RefreshLanguage();
        }
    }

    internal ScanSortState State { get; } = new();

    internal ScanSortViewModel(ISettingsStore settings, Action resort)
    {
        _settings = settings;
        _resort = resort;

        Load();
    }

    partial void OnSelectedOptionChanged(ScanSortOption? value)
    {
        if (value is null)
        {
            return;
        }

        State.Field = value.Field;
        Persist(() => _settings.SetEnum(SettingsKeys.ScanSortMode, value.Field));
        _resort();
    }

    partial void OnInvertChanged(bool value)
    {
        State.Invert = value;
        Persist(() => _settings.SetBool(SettingsKeys.ScanSortInvert, value));
        _resort();
    }

    private void Load()
    {
        _suppressPersist = true;

        var field = _settings.GetEnum(SettingsKeys.ScanSortMode, AppDefaults.ScanSortModeDefault);
        var invert = _settings.GetBool(SettingsKeys.ScanSortInvert, AppDefaults.ScanSortInvertDefault);

        State.Field = field;
        State.Invert = invert;

        Invert = invert;
        SelectedOption = Options.FirstOrDefault(option => option.Field == field)
            ?? Options.First(option => option.Field == AppDefaults.ScanSortModeDefault);

        _suppressPersist = false;
    }

    private void Persist(Action write)
    {
        if (!_suppressPersist)
        {
            write();
        }
    }
}
