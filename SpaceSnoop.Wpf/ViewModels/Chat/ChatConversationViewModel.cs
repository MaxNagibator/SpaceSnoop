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

    public string Subtitle => $"{Strings.Format_Chat_Conv_MessagesWord(Record.Messages.Count)} · {Record.UpdatedUtc.ToLocalTime():d MMMM, HH:mm}";

    public ChatConversationViewModel(ChatConversationRecord record)
    {
        _record = record;
    }

}
