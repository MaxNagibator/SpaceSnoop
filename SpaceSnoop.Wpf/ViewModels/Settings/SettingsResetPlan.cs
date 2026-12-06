namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed class SettingsResetPlan : ObservableObject
{
    private readonly Func<string> _hintProvider;
    private readonly Func<IReadOnlyList<string>> _untouchedProvider;
    private IReadOnlyList<string> _restored;

    public SettingsResetPlan(
        string sectionKey,
        string hint,
        IReadOnlyList<SettingsResetField> fields,
        IReadOnlyList<string> untouched)
        : this(sectionKey, () => hint, fields, () => untouched)
    {
    }

    public SettingsResetPlan(
        string sectionKey,
        Func<string> hintProvider,
        IReadOnlyList<SettingsResetField> fields,
        Func<IReadOnlyList<string>> untouchedProvider)
    {
        ArgumentNullException.ThrowIfNull(hintProvider);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(untouchedProvider);

        SectionKey = sectionKey;
        _hintProvider = hintProvider;
        Fields = fields;
        _untouchedProvider = untouchedProvider;
        _restored = BuildRestored(fields);
    }

    public string SectionKey { get; }

    public string Hint => _hintProvider();

    public IReadOnlyList<SettingsResetField> Fields { get; }

    public IReadOnlyList<string> Untouched => _untouchedProvider();

    public IReadOnlyList<string> Restored => _restored;

    public bool CanReset => Fields.Count > 0;

    public void Reset()
    {
        foreach (var field in Fields)
        {
            field.Apply();
        }
    }

    public string Describe(string sectionTitle)
    {
        var restored = LocalizationSource.Instance.Format("Settings.Reset.PlanRestored", sectionTitle, string.Join(", ", Restored));
        var untouched = Untouched;

        return untouched.Count == 0
            ? restored
            : LocalizationSource.Instance.Format("Settings.Reset.PlanUntouched", restored, string.Join(", ", untouched));
    }

    internal void RefreshLanguage()
    {
        _restored = BuildRestored(Fields);
        OnPropertyChanged(nameof(Hint));
        OnPropertyChanged(nameof(Restored));
        OnPropertyChanged(nameof(Untouched));
    }

    private static string[] BuildRestored(IReadOnlyList<SettingsResetField> fields)
    {
        return fields.Select(static x => x.Label).ToArray();
    }
}
