using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Chat;

public sealed class ChatExample : ObservableObject
{
    private readonly Func<string> _text;

    public string Text => _text();

    public PackIconLucideKind Icon { get; }

    public ChatExample(string text, PackIconLucideKind icon)
        : this(() => text, icon)
    {
    }

    public ChatExample(Func<string> text, PackIconLucideKind icon)
    {
        _text = text;
        Icon = icon;
    }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(Text));
    }
}
