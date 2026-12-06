using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public sealed class EnumOption<T> : ObservableObject
    where T : struct, Enum
{
    private readonly Func<string> _labelProvider;
    private readonly Func<string?>? _segmentProvider;
    private readonly Func<string?>? _tooltipProvider;

    public EnumOption(
        T value,
        string label,
        PackIconLucideKind kind = PackIconLucideKind.Circle,
        string? segmentText = null,
        string? tooltip = null)
    {
        Value = value;
        Kind = kind;
        _labelProvider = () => label;
        _segmentProvider = segmentText is null ? null : () => segmentText;
        _tooltipProvider = tooltip is null ? null : () => tooltip;
    }

    private EnumOption(
        T value,
        PackIconLucideKind kind,
        string labelKey,
        string? segmentKey,
        string? tooltipKey)
    {
        Value = value;
        Kind = kind;
        _labelProvider = () => LocalizationSource.Instance.Get(labelKey);
        _segmentProvider = segmentKey is null ? null : () => LocalizationSource.Instance.Get(segmentKey);
        _tooltipProvider = tooltipKey is null ? null : () => LocalizationSource.Instance.Get(tooltipKey);
        LocalizationSource.Instance.SubscribeWeak(this, static option => option.OnLanguageChanged());
    }

    public T Value { get; }

    public PackIconLucideKind Kind { get; }

    public string Label => _labelProvider();

    public string? SegmentText => _segmentProvider?.Invoke();

    public string Text => SegmentText ?? Label;

    public string? Tooltip => _tooltipProvider?.Invoke();

    public static EnumOption<T> Localized(
        T value,
        string labelKey,
        PackIconLucideKind kind = PackIconLucideKind.Circle,
        string? segmentKey = null,
        string? tooltipKey = null)
    {
        return new(value, kind, labelKey, segmentKey, tooltipKey);
    }

    public override string ToString()
    {
        return Label;
    }

    private void OnLanguageChanged()
    {
        OnPropertyChanged(nameof(Label));
        OnPropertyChanged(nameof(SegmentText));
        OnPropertyChanged(nameof(Text));
        OnPropertyChanged(nameof(Tooltip));
    }
}
