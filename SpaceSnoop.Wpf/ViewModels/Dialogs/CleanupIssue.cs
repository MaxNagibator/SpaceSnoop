using System.IO;
using CoreStrings = SpaceSnoop.Core.Localization.Strings;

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
        var end = details.Length == 0 ? -1 : details[0] switch
        {
            '«' => details.IndexOf("»: ", StringComparison.Ordinal),
            '"' => details.IndexOf("\": ", 1, StringComparison.Ordinal),
            _ => -1,
        };
        if (end < 2)
        {
            return new(Strings.Dialog_CleanupIssue_FallbackName, Strings.Dialog_CleanupIssue_FallbackReason, details);
        }

        var subject = details[1..end];
        var message = details[(end + 3)..];
        if (Enum.GetValues<CleanupAvailability>().Any(availability =>
            availability != CleanupAvailability.Available && message == CleanupText.Availability(availability)))
        {
            return new(subject, char.ToUpperInvariant(message[0]) + message[1..], details);
        }

        var name = Path.GetFileName(subject.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var reason = details switch
        {
            _ when details == CoreStrings.Format_Cleanup_Service_FileChanged(subject) => Strings.Dialog_CleanupIssue_Changed,
            _ when details == CoreStrings.Format_Cleanup_Service_DirectoryUnreadable(subject) => Strings.Dialog_CleanupIssue_Unreadable,
            _ when details.StartsWith(CoreStrings.Format_Cleanup_Service_DirectoryNotRemoved(subject, string.Empty), StringComparison.Ordinal) => Strings.Dialog_CleanupIssue_DirNotRemoved,
            _ => Strings.Dialog_CleanupIssue_FailedDelete,
        };

        return new(name.Length > 0 ? name : subject, reason, details);
    }
}
