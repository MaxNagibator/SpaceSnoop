using MahApps.Metro.IconPacks;
using System.IO.Compression;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public static class SettingsOptions
{
    public static IReadOnlyList<EnumOption<StartupPage>> StartupPages { get; } =
    [
        new(StartupPage.LastUsed, Strings.Settings_Option_Startup_LastUsed, PackIconLucideKind.Clock, Strings.Settings_Option_Startup_LastUsedShort, Strings.Settings_Option_Startup_LastUsedTip),
        new(StartupPage.Scan, Strings.Shell_Nav_Scan, PackIconLucideKind.HardDrive, Tooltip: Strings.Settings_Option_Startup_ScanTip),
        new(StartupPage.Sync, Strings.Settings_Section_Sync, PackIconLucideKind.FolderSync, Tooltip: Strings.Settings_Option_Startup_SyncTip),
        new(StartupPage.Logs, Strings.Settings_Option_Startup_Logs, PackIconLucideKind.FileText, Tooltip: Strings.Settings_Option_Startup_LogsTip),
    ];

    public static IReadOnlyList<EnumOption<StartupAdminMode>> StartupAdminModes { get; } =
    [
        new(StartupAdminMode.Ask, Strings.Settings_Option_Admin_Ask, PackIconLucideKind.ShieldAlert, Tooltip: Strings.Settings_Option_Admin_AskTip),
        new(StartupAdminMode.WithoutAdmin, Strings.Settings_Option_Admin_WithoutAdmin, PackIconLucideKind.Shield, Strings.Settings_Option_Admin_WithoutAdminShort, Strings.Settings_Option_Admin_WithoutAdminTip),
        new(StartupAdminMode.AlwaysAdmin, Strings.Settings_Option_Admin_AlwaysAdmin, PackIconLucideKind.ShieldCheck, Tooltip: Strings.Settings_Option_Admin_AlwaysAdminTip),
    ];

    public static IReadOnlyList<EnumOption<DeleteMode>> DeleteModes { get; } =
    [
        new(DeleteMode.RecycleBin, Strings.Settings_Option_Delete_RecycleBin, PackIconLucideKind.Trash2, Tooltip: Strings.Settings_Option_Delete_RecycleBinTip),
        new(DeleteMode.Permanent, Strings.Settings_Option_Delete_Permanent, PackIconLucideKind.TriangleAlert, Tooltip: Strings.Settings_Option_Delete_PermanentTip),
    ];

    public static IReadOnlyList<EnumOption<CompressionLevel>> CompressionLevels { get; } =
    [
        new(CompressionLevel.NoCompression, Strings.Settings_Option_Compression_None, PackIconLucideKind.Package, Strings.Settings_Option_Compression_NoneShort, Strings.Settings_Option_Compression_NoneTip),
        new(CompressionLevel.Fastest, Strings.Settings_Option_Compression_Fastest, PackIconLucideKind.Zap, Tooltip: Strings.Settings_Option_Compression_FastestTip),
        new(CompressionLevel.Optimal, Strings.Settings_Option_Compression_Optimal, PackIconLucideKind.Sparkles, Tooltip: Strings.Settings_Option_Compression_OptimalTip),
        new(CompressionLevel.SmallestSize, Strings.Settings_Option_Compression_Smallest, PackIconLucideKind.Shrink, Strings.Settings_Option_Compression_SmallestShort, Strings.Settings_Option_Compression_SmallestTip),
    ];

    public static IReadOnlyList<EnumOption<GitFolderPromptChoice>> GitFolders { get; } =
    [
        new(GitFolderPromptChoice.Ask, Strings.Settings_Option_Admin_Ask, PackIconLucideKind.MessageCircle, Tooltip: Strings.Settings_Option_Git_AskTip),
        new(GitFolderPromptChoice.Skip, Strings.Settings_Option_Git_Skip, PackIconLucideKind.Ban, Strings.Settings_Option_Git_SkipShort, Strings.Settings_Option_Git_SkipTip),
        new(GitFolderPromptChoice.Keep, Strings.Settings_Option_Git_Keep, PackIconLucideKind.FolderGit2, Tooltip: Strings.Settings_Option_Git_KeepTip),
    ];

    public static IReadOnlyList<SegmentOption> AgentBackends { get; } =
    [
        new(PackIconLucideKind.Bot, "Claude Code", Strings.Settings_Option_Backend_ClaudeTip),
        new(PackIconLucideKind.SquareTerminal, "Codex", Strings.Settings_Option_Backend_CodexTip),
        new(PackIconLucideKind.SquareCode, "OpenCode", Strings.Settings_Option_Backend_OpenCodeTip),
        new(PackIconLucideKind.Bot, "Antigravity", Strings.Settings_Option_Backend_AntigravityTip),
    ];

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
}
