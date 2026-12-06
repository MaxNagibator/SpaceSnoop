using System.IO;

namespace SpaceSnoop.Wpf.ViewModels.Dialogs;

public sealed partial class CleanupIssue(string name, string reason, string details) : ObservableObject
{
    [ObservableProperty]
    private bool _isExpanded;

    public string Name { get; } = name;

    public string Reason { get; } = reason;

    public string Details { get; } = details;

    public static CleanupIssue From(string details)
    {
        var (subject, message) = ParseSubjectAndMessage(details);
        if (subject is null || message is null)
        {
            return new(
                LocalizationSource.Instance.Get("Dialog.CleanupIssue.FallbackName"),
                LocalizationSource.Instance.Get("Dialog.CleanupIssue.FallbackReason"),
                details);
        }

        if (Enum.GetValues<CleanupAvailability>().Any(availability =>
            availability != CleanupAvailability.Available && message == CleanupText.Availability(availability)))
        {
            return new(subject, char.ToUpperInvariant(message[0]) + message[1..], details);
        }

        var name = Path.GetFileName(subject.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var reason = message switch
        {
            "файл изменился после обхода" or "file changed after scan" => LocalizationSource.Instance.Get("Dialog.CleanupIssue.Changed"),
            "каталог не читается" or "directory is unreadable" => LocalizationSource.Instance.Get("Dialog.CleanupIssue.Unreadable"),
            _ when message.StartsWith("каталог не удалён – ", StringComparison.Ordinal)
                || message.StartsWith("directory was not deleted – ", StringComparison.Ordinal) => LocalizationSource.Instance.Get("Dialog.CleanupIssue.DirNotRemoved"),
            _ => LocalizationSource.Instance.Get("Dialog.CleanupIssue.FailedDelete"),
        };

        return new(name.Length > 0 ? name : subject, reason, details);
    }

    private static (string? Subject, string? Message) ParseSubjectAndMessage(string details)
    {
        if (details.StartsWith('«') && details.IndexOf("»: ", StringComparison.Ordinal) is int ruEnd and >= 2)
        {
            return (details[1..ruEnd], details[(ruEnd + 3)..]);
        }

        if (details.StartsWith('"') && details.IndexOf("\": ", StringComparison.Ordinal) is int enEnd and >= 2)
        {
            return (details[1..enEnd], details[(enEnd + 3)..]);
        }

        return (null, null);
    }
}
