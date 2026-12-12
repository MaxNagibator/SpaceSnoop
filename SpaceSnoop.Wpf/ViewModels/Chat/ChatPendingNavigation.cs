using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Chat;

public sealed record ChatPendingNavigation(string Key, string Page, PackIconLucideKind Icon)
{
    public string Text => Strings.Format_Chat_Nav_PreparedText(AgentPersona.Name, Page);

    public string ActionText => Strings.Format_Chat_Nav_OpenAction(Page);

    public static ChatPendingNavigation? For(string sectionKey)
    {
        return sectionKey switch
        {
            SectionKey.Scan => new(sectionKey, Strings.Shell_Nav_Scan, PackIconLucideKind.HardDrive),
            SectionKey.Sync => new(sectionKey, Strings.Settings_Section_Sync, PackIconLucideKind.FolderSync),
            _ => null,
        };
    }
}
