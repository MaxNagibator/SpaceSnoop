using MahApps.Metro.IconPacks;
using System.IO.Compression;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public static class SettingsOptions
{
    private static readonly (PackIconLucideKind Kind, string Text, string TooltipKey)[] AgentBackendDescriptors =
    [
        (PackIconLucideKind.Bot, "Claude Code", "Settings.Option.Backend.ClaudeTip"),
        (PackIconLucideKind.SquareTerminal, "Codex", "Settings.Option.Backend.CodexTip"),
        (PackIconLucideKind.SquareCode, "OpenCode", "Settings.Option.Backend.OpenCodeTip"),
        (PackIconLucideKind.Bot, "Antigravity", "Settings.Option.Backend.AntigravityTip"),
    ];

    private static IReadOnlyList<SegmentOption> _agentBackends = CreateAndSubscribeAgentBackends();

    private static IReadOnlyList<SegmentOption> CreateAndSubscribeAgentBackends()
    {
        LocalizationSource.Instance.LanguageChanged += static (_, _) => _agentBackends = BuildAgentBackends();
        return BuildAgentBackends();
    }

    public static IReadOnlyList<EnumOption<AppLanguage>> Languages { get; } =
    [
        EnumOption<AppLanguage>.Localized(AppLanguage.System, "Language.System", PackIconLucideKind.Monitor, tooltipKey: "Language.SystemTooltip"),
        EnumOption<AppLanguage>.Localized(AppLanguage.English, "Language.English", PackIconLucideKind.Languages, tooltipKey: "Language.EnglishTooltip"),
        EnumOption<AppLanguage>.Localized(AppLanguage.Russian, "Language.Russian", PackIconLucideKind.Languages, tooltipKey: "Language.RussianTooltip"),
    ];

    public static IReadOnlyList<EnumOption<StartupPage>> StartupPages { get; } =
    [
        EnumOption<StartupPage>.Localized(StartupPage.LastUsed, "Settings.Option.Startup.LastUsed", PackIconLucideKind.Clock, "Settings.Option.Startup.LastUsedShort", "Settings.Option.Startup.LastUsedTip"),
        EnumOption<StartupPage>.Localized(StartupPage.Scan, "Settings.Option.Startup.Scan", PackIconLucideKind.HardDrive, tooltipKey: "Settings.Option.Startup.ScanTip"),
        EnumOption<StartupPage>.Localized(StartupPage.Sync, "Settings.Option.Startup.Sync", PackIconLucideKind.FolderSync, tooltipKey: "Settings.Option.Startup.SyncTip"),
        EnumOption<StartupPage>.Localized(StartupPage.Logs, "Settings.Option.Startup.Logs", PackIconLucideKind.FileText, tooltipKey: "Settings.Option.Startup.LogsTip"),
    ];

    public static IReadOnlyList<EnumOption<StartupAdminMode>> StartupAdminModes { get; } =
    [
        EnumOption<StartupAdminMode>.Localized(StartupAdminMode.Ask, "Settings.Option.Admin.Ask", PackIconLucideKind.ShieldAlert, tooltipKey: "Settings.Option.Admin.AskTip"),
        EnumOption<StartupAdminMode>.Localized(StartupAdminMode.WithoutAdmin, "Settings.Option.Admin.WithoutAdmin", PackIconLucideKind.Shield, "Settings.Option.Admin.WithoutAdminShort", "Settings.Option.Admin.WithoutAdminTip"),
        EnumOption<StartupAdminMode>.Localized(StartupAdminMode.AlwaysAdmin, "Settings.Option.Admin.AlwaysAdmin", PackIconLucideKind.ShieldCheck, tooltipKey: "Settings.Option.Admin.AlwaysAdminTip"),
    ];

    public static IReadOnlyList<EnumOption<DeleteMode>> DeleteModes { get; } =
    [
        EnumOption<DeleteMode>.Localized(DeleteMode.RecycleBin, "Settings.Option.Delete.RecycleBin", PackIconLucideKind.Trash2, tooltipKey: "Settings.Option.Delete.RecycleBinTip"),
        EnumOption<DeleteMode>.Localized(DeleteMode.Permanent, "Settings.Option.Delete.Permanent", PackIconLucideKind.TriangleAlert, tooltipKey: "Settings.Option.Delete.PermanentTip"),
    ];

    public static IReadOnlyList<EnumOption<CompressionLevel>> CompressionLevels { get; } =
    [
        EnumOption<CompressionLevel>.Localized(CompressionLevel.NoCompression, "Settings.Option.Compression.None", PackIconLucideKind.Package, "Settings.Option.Compression.NoneShort", "Settings.Option.Compression.NoneTip"),
        EnumOption<CompressionLevel>.Localized(CompressionLevel.Fastest, "Settings.Option.Compression.Fastest", PackIconLucideKind.Zap, tooltipKey: "Settings.Option.Compression.FastestTip"),
        EnumOption<CompressionLevel>.Localized(CompressionLevel.Optimal, "Settings.Option.Compression.Optimal", PackIconLucideKind.Sparkles, tooltipKey: "Settings.Option.Compression.OptimalTip"),
        EnumOption<CompressionLevel>.Localized(CompressionLevel.SmallestSize, "Settings.Option.Compression.Smallest", PackIconLucideKind.Shrink, "Settings.Option.Compression.SmallestShort", "Settings.Option.Compression.SmallestTip"),
    ];

    public static IReadOnlyList<EnumOption<GitFolderPromptChoice>> GitFolders { get; } =
    [
        EnumOption<GitFolderPromptChoice>.Localized(GitFolderPromptChoice.Ask, "Settings.Option.Git.Ask", PackIconLucideKind.MessageCircle, tooltipKey: "Settings.Option.Git.AskTip"),
        EnumOption<GitFolderPromptChoice>.Localized(GitFolderPromptChoice.Skip, "Settings.Option.Git.Skip", PackIconLucideKind.Ban, "Settings.Option.Git.SkipShort", "Settings.Option.Git.SkipTip"),
        EnumOption<GitFolderPromptChoice>.Localized(GitFolderPromptChoice.Keep, "Settings.Option.Git.Keep", PackIconLucideKind.FolderGit2, tooltipKey: "Settings.Option.Git.KeepTip"),
    ];

    public static IReadOnlyList<SegmentOption> AgentBackends => _agentBackends;

    public static string LabelOf<T>(IReadOnlyList<EnumOption<T>> options, T value)
        where T : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(options);

        return options.First(option => option.Value.Equals(value)).Label;
    }

    public static string LabelOf(AgentBackendKind backend)
    {
        return AgentBackends[AgentBackendChoice.Order.IndexOf(backend)].Text;
    }

    private static SegmentOption[] BuildAgentBackends()
    {
        return Array.ConvertAll(
            AgentBackendDescriptors,
            static entry => new SegmentOption(entry.Kind, entry.Text, LocalizationSource.Instance.Get(entry.TooltipKey)));
    }
}
