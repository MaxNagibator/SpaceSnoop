using MahApps.Metro.IconPacks;

namespace SpaceSnoop.Wpf.ViewModels.Chat;

public sealed record ChatPendingNavigation(string Key, string Page, PackIconLucideKind Icon)
{
    public string Text => LocalizationSource.Instance.Format("Chat.Nav.PreparedText", AgentPersona.Name, Page);

    public string ActionText => LocalizationSource.Instance.Format("Chat.Nav.OpenAction", Page);

    public static ChatPendingNavigation? For(string sectionKey)
    {
        return sectionKey switch
        {
            SectionKey.Scan => new(sectionKey, LocalizationSource.Instance.Get("Scan.PageTitle"), PackIconLucideKind.HardDrive),
            SectionKey.Sync => new(sectionKey, LocalizationSource.Instance.Get("Sync.PageTitle"), PackIconLucideKind.FolderSync),
            _ => null,
        };
    }
}
