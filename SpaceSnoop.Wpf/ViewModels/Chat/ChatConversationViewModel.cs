namespace SpaceSnoop.Wpf.ViewModels.Chat;

public sealed partial class ChatConversationViewModel : ObservableObject
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Subtitle))]
    private ChatConversationRecord _record;

    [ObservableProperty]
    private bool _isCurrent;

    public string Id => Record.Id;

    public string Title => Record.Title.Length > 0 ? Record.Title : ChatHistoryStore.UntitledConversation;

    public string Subtitle => $"{Record.Messages.Count} {LocalizationSource.Instance.PluralWord(Record.Messages.Count, "Chat.Conv.MessagesWord")} · {Record.UpdatedUtc.ToLocalTime():d MMMM, HH:mm}";

    public ChatConversationViewModel(ChatConversationRecord record)
    {
        _record = record;
    }

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Subtitle));
    }
}
