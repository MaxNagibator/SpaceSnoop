using System.ComponentModel;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed partial class SettingsViewModel
{
    [RelayCommand(CanExecute = nameof(CanResetSection))]
    private void ResetSection(string? sectionKey)
    {
        if (sectionKey is null || !ResetPlans.TryGetValue(sectionKey, out var plan) || !plan.CanReset)
        {
            return;
        }

        var oldLanguage = SavedLanguage;
        plan.Reset();
        NotifyDerivedOptions();
        RefreshResetAvailability();

        var title = Sections[sectionKey].Title;
        _logger.SettingsSectionReset(sectionKey, string.Join(", ", plan.Fields.Select(field => field.Key)));
        _notifier.Notify(plan.Describe(title));
        if (SavedLanguage != oldLanguage)
        {
            OfferLanguageRestart();
        }
    }

    private bool CanResetSection(string? sectionKey)
    {
        return sectionKey is not null && ResetPlans.TryGetValue(sectionKey, out var plan) && plan.CanReset;
    }

    private void ResetField(SettingsResetField field)
    {
        var oldLanguage = SavedLanguage;
        field.Apply();
        NotifyDerivedOptions();
        RefreshResetAvailability();

        _logger.SettingsFieldReset(field.Key, _settings.GetStringValue(field.Key) ?? string.Empty);
        _notifier.Notify(Strings.Format_Settings_Reset_FieldToast(field.Label, field.DefaultText));
        if (SavedLanguage != oldLanguage)
        {
            OfferLanguageRestart();
        }
    }

    private void OnPreferencesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        RefreshResetAvailability();
    }

    private void NotifyDerivedOptions()
    {
        OnPropertyChanged(nameof(SelectedLanguage));
        OnPropertyChanged(nameof(SelectedStartupOption));
        OnPropertyChanged(nameof(SelectedStartupAdminOption));
        OnPropertyChanged(nameof(SelectedDeleteModeOption));
        OnPropertyChanged(nameof(SelectedCompressionOption));
        OnPropertyChanged(nameof(SelectedGitFolderOption));
        NotifyAgentBackendChanged();
    }

    private void RefreshResetAvailability()
    {
        foreach (var field in ResetFields.Values)
        {
            field.RefreshAvailability();
        }
    }
}
