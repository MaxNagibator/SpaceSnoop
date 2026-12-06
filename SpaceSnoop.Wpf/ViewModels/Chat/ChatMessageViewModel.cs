using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Text;

namespace SpaceSnoop.Wpf.ViewModels.Chat;

public sealed partial class ChatMessageViewModel : ObservableObject
{
    private readonly StringBuilder _builder = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasText), nameof(LooksTruncated))]
    private string _text = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText), nameof(ShowStatus), nameof(CanRetry), nameof(LooksTruncated))]
    private bool _isStreaming;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry), nameof(LooksTruncated))]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry), nameof(LooksTruncated))]
    private bool _isCancelled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRetry))]
    private bool _isLast;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTranscript))]
    private string? _transcriptPath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUsage), nameof(UsageText))]
    private double? _costUsd;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUsage), nameof(UsageText))]
    private long? _tokens;

    public ChatRole Role { get; }

    public bool IsUser => Role == ChatRole.User;

    public string AuthorName => IsUser ? LocalizationSource.Instance.Get("Chat.Message.UserName") : AgentPersona.Name;

    public bool HasText => Text.Length > 0;

    public bool ShowStatus => IsStreaming;

    public bool CanRetry => !IsUser && IsLast && !IsStreaming;

    public bool CanRewind => IsUser;

    public bool LooksTruncated => !IsUser && !IsStreaming && !IsError && !IsCancelled && ChatAnswer.LooksTruncated(Text);

    public bool HasTranscript => TranscriptPath is { Length: > 0 };

    public string StatusText => ToolCalls.Count > 0 ? AgentPersona.WorkingOn(ToolCalls[^1].Text) : AgentPersona.Thinking;

    public bool HasUsage => CostUsd > 0 || Tokens > 0;

    public string UsageText => CostUsd > 0
        ? LocalizationSource.Instance.Format("Chat.Message.CostUsd", $"{CostUsd:0.0000}")
        : LocalizationSource.Instance.Format("Chat.Message.TokensCount", $"{Tokens:N0}");

    internal void RefreshLanguage()
    {
        OnPropertyChanged(nameof(AuthorName));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(UsageText));
    }

    public ObservableCollection<ChatToolCall> ToolCalls { get; } = [];

    public ObservableCollection<ChatToolBadge> ToolBadges { get; } = [];

    public ChatMessageViewModel(ChatRole role, string text = "")
    {
        Role = role;

        if (text.Length > 0)
        {
            _builder.Append(text);
            _text = text;
        }

        ToolCalls.CollectionChanged += OnToolCallsChanged;
    }

    public static ChatMessageViewModel Restore(ChatMessageRecord record)
    {
        var message = new ChatMessageViewModel(record.Role, record.Text)
        {
            IsError = record.IsError,
            IsCancelled = record.IsCancelled,
            CostUsd = record.CostUsd,
            Tokens = record.Tokens,
            TranscriptPath = record.TranscriptPath,
        };

        for (var index = 0; index < record.Tools.Count; index++)
        {
            message.ToolCalls.Add(ChatToolCall.From(record.Tools[index], record.ToolArguments.ElementAtOrDefault(index)));
        }

        return message;
    }

    public ChatMessageRecord ToRecord()
    {
        return new()
        {
            Role = Role,
            Text = Text,
            IsError = IsError,
            IsCancelled = IsCancelled,
            CostUsd = CostUsd,
            Tokens = Tokens,
            TranscriptPath = TranscriptPath,
            Tools = [.. ToolCalls.Select(call => call.Name)],
            ToolArguments = [.. ToolCalls.Select(call => call.Arguments)],
        };
    }

    public void DropPreamble()
    {
        if (_builder.Length == 0)
        {
            return;
        }

        _builder.Clear();
        Text = string.Empty;
    }

    public void Append(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        _builder.Append(text);
        Text = _builder.ToString();
    }

    private void OnToolCallsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        foreach (var call in e.NewItems?.OfType<ChatToolCall>() ?? [])
        {
            Fold(call);
        }

        OnPropertyChanged(nameof(StatusText));
    }

    private void Fold(ChatToolCall call)
    {
        if (ToolBadges.Count > 0 && ToolBadges[^1].Name == call.Name)
        {
            ToolBadges[^1].Add(call);

            return;
        }

        ToolBadges.Add(new(call));
    }
}
