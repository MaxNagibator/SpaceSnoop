using KeepShell.Updates;
using KeepShell.Updates.Wpf;

namespace SpaceSnoop.Wpf.ViewModels.Settings;

public static class SettingsResetCatalog
{
    private const double ScaleTolerance = 0.005;

    public static IReadOnlyDictionary<string, SettingsResetPlan> Build(
        ThemeSelectionViewModel theme,
        ShellPreferences shell,
        ScanPreferences scan,
        OperationPreferences operations,
        UpdateSettingsSectionViewModel updater,
        McpPreferences mcp,
        AgentPreferences agent,
        ISettingsStore settings,
        Action<SettingsResetField> onFieldReset,
        UpdateSettingsKeys? updateKeys = null)
    {
        ArgumentNullException.ThrowIfNull(theme);
        ArgumentNullException.ThrowIfNull(shell);
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(operations);
        ArgumentNullException.ThrowIfNull(updater);
        ArgumentNullException.ThrowIfNull(mcp);
        ArgumentNullException.ThrowIfNull(agent);
        ArgumentNullException.ThrowIfNull(settings);

        updateKeys ??= UpdateSetup.SettingsKeys;

        SettingsResetField Field(string key, string labelKey, Func<string> defaultText, Func<bool> isDefault, Action apply)
        {
            return new(key, () => LocalizationSource.Instance.Get(labelKey), defaultText, isDefault, apply, onFieldReset);
        }

        SettingsResetPlan[] plans =
        [
            new(
                "appearance",
                static () => LocalizationSource.Instance.Get("Settings.Appearance.ResetHint"),
                [
                    Field(
                        SettingsKeys.Theme,
                        "Settings.Reset.Appearance.Theme",
                        static () => AppThemes.SystemDisplayName,
                        () => string.IsNullOrWhiteSpace(theme.PreferredKey)
                              || string.Equals(theme.PreferredKey, AppDefaults.ThemeDefault, StringComparison.OrdinalIgnoreCase),
                        () => theme.Select(AppDefaults.ThemeDefault)),
                    Field(
                        SettingsKeys.Language,
                        "Settings.Appearance.Language.ResetLabel",
                        static () => SettingsOptions.LabelOf(SettingsOptions.Languages, AppDefaults.LanguageDefault),
                        () => shell.Language == AppDefaults.LanguageDefault,
                        () => shell.Language = AppDefaults.LanguageDefault),
                    Field(
                        SettingsKeys.FontScale,
                        "Settings.Reset.Appearance.FontScale",
                        static () => $"{FontScaleManager.DefaultScale * 100:F0} %",
                        () => Math.Abs(shell.FontScale - FontScaleManager.DefaultScale) < ScaleTolerance,
                        () => shell.FontScale = FontScaleManager.DefaultScale),
                    Field(
                        SettingsKeys.ShowPageHeader,
                        "Settings.Reset.Appearance.PageHeader",
                        static () => Flag(AppDefaults.ShowPageHeaderDefault),
                        () => shell.ShowPageHeader == AppDefaults.ShowPageHeaderDefault,
                        () => shell.ShowPageHeader = AppDefaults.ShowPageHeaderDefault),
                    Field(
                        SettingsKeys.EnableToastNotifications,
                        "Settings.Reset.Appearance.Toasts",
                        static () => Flag(AppDefaults.ToastNotificationsDefault),
                        () => shell.EnableToastNotifications == AppDefaults.ToastNotificationsDefault,
                        () => shell.EnableToastNotifications = AppDefaults.ToastNotificationsDefault),
                    Field(
                        SettingsKeys.PerformanceHud,
                        "Settings.Reset.Appearance.PerfHud",
                        static () => Flag(AppDefaults.PerformanceHudDefault),
                        () => shell.ShowPerformanceHud == AppDefaults.PerformanceHudDefault,
                        () => shell.ShowPerformanceHud = AppDefaults.PerformanceHudDefault),
                ],
                static () => []),

            new(
                "startup",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Startup.Hint"),
                [
                    Field(
                        SettingsKeys.StartupPage,
                        "Settings.Reset.Startup.Page",
                        static () => SettingsOptions.LabelOf(SettingsOptions.StartupPages, AppDefaults.StartupPageDefault),
                        () => shell.StartupPage == AppDefaults.StartupPageDefault,
                        () => shell.StartupPage = AppDefaults.StartupPageDefault),
                    Field(
                        SettingsKeys.NavCollapsed,
                        "Settings.Reset.Startup.NavCollapsed",
                        static () => Flag(AppDefaults.NavCollapsedDefault),
                        () => shell.NavCollapsed == AppDefaults.NavCollapsedDefault,
                        () => shell.NavCollapsed = AppDefaults.NavCollapsedDefault),
                    Field(
                        SettingsKeys.StartupAdmin,
                        "Settings.Reset.Startup.Admin",
                        static () => SettingsOptions.LabelOf(SettingsOptions.StartupAdminModes, AppDefaults.StartupAdminDefault),
                        () => shell.StartupAdmin == AppDefaults.StartupAdminDefault,
                        () => shell.StartupAdmin = AppDefaults.StartupAdminDefault),
                ],
                static () => []),

            new(
                "scan",
                () => LocalizationSource.Instance.Format("Settings.Reset.Scan.Hint", scan.DefaultParallelism, scan.ParallelismCeiling),
                [
                    Field(
                        SettingsKeys.ScanMultithreading,
                        "Settings.Reset.Scan.Multithreading",
                        static () => Flag(AppDefaults.ScanMultithreadingDefault),
                        () => scan.UseMultithreading == AppDefaults.ScanMultithreadingDefault,
                        () => scan.UseMultithreading = AppDefaults.ScanMultithreadingDefault),
                    Field(
                        SettingsKeys.ScanParallelism,
                        "Settings.Reset.Scan.Parallelism",
                        () => $"{scan.DefaultParallelism}",
                        () => scan.MaxParallelism == scan.DefaultParallelism,
                        () => scan.MaxParallelism = scan.DefaultParallelism),
                    Field(
                        SettingsKeys.ScanMediaAware,
                        "Settings.Reset.Scan.MediaAware",
                        static () => Flag(AppDefaults.ScanMediaAwareDefault),
                        () => scan.MediaAware == AppDefaults.ScanMediaAwareDefault,
                        () => scan.MediaAware = AppDefaults.ScanMediaAwareDefault),
                    Field(
                        SettingsKeys.ScanMftEnabled,
                        "Settings.Reset.Scan.MftEnabled",
                        static () => Flag(AppDefaults.ScanMftEnabledDefault),
                        () => scan.MftEnabled == AppDefaults.ScanMftEnabledDefault,
                        () => scan.MftEnabled = AppDefaults.ScanMftEnabledDefault),
                    Field(
                        SettingsKeys.ScanMftRootOnly,
                        "Settings.Reset.Scan.MftRootOnly",
                        static () => Flag(AppDefaults.ScanMftRootOnlyDefault),
                        () => scan.MftRootOnly == AppDefaults.ScanMftRootOnlyDefault,
                        () => scan.MftRootOnly = AppDefaults.ScanMftRootOnlyDefault),
                    Field(
                        SettingsKeys.ScanMftRawDisk,
                        "Settings.Reset.Scan.MftRawDisk",
                        static () => Flag(AppDefaults.ScanMftRawDiskDefault),
                        () => scan.MftRawDisk == AppDefaults.ScanMftRawDiskDefault,
                        () => scan.MftRawDisk = AppDefaults.ScanMftRawDiskDefault),
                    Field(
                        SettingsKeys.ScanReleaseBeforeRescan,
                        "Settings.Reset.Scan.ReleaseBefore",
                        static () => Flag(AppDefaults.ScanReleaseBeforeRescanDefault),
                        () => scan.ReleaseBeforeRescan == AppDefaults.ScanReleaseBeforeRescanDefault,
                        () => scan.ReleaseBeforeRescan = AppDefaults.ScanReleaseBeforeRescanDefault),
                    Field(
                        SettingsKeys.ScanConfirmRescan,
                        "Settings.Reset.Scan.ConfirmRescan",
                        static () => Flag(AppDefaults.ScanConfirmRescanDefault),
                        () => scan.ConfirmRescan == AppDefaults.ScanConfirmRescanDefault,
                        () => scan.ConfirmRescan = AppDefaults.ScanConfirmRescanDefault),
                    Field(
                        SettingsKeys.ScanReturnMemoryAfterScan,
                        "Settings.Reset.Scan.ReturnMemory",
                        static () => Flag(AppDefaults.ScanReturnMemoryAfterScanDefault),
                        () => scan.ReturnMemoryAfterScan == AppDefaults.ScanReturnMemoryAfterScanDefault,
                        () => scan.ReturnMemoryAfterScan = AppDefaults.ScanReturnMemoryAfterScanDefault),
                    Field(
                        SettingsKeys.ScanIntensity,
                        "Settings.Reset.Scan.Intensity",
                        static () => $"{AppDefaults.IntensityDefault:F0}",
                        () => Math.Abs(scan.Intensity - AppDefaults.IntensityDefault) < ScaleTolerance,
                        () => scan.Intensity = AppDefaults.IntensityDefault),
                    Field(
                        SettingsKeys.ScanRevealFiles,
                        "Settings.Reset.Scan.RevealFiles",
                        static () => Flag(AppDefaults.ScanRevealFilesDefault),
                        () => scan.RevealFiles == AppDefaults.ScanRevealFilesDefault,
                        () => scan.RevealFiles = AppDefaults.ScanRevealFilesDefault),
                ],
                static () => []),

            new(
                "sync",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Sync.Hint"),
                [
                    Field(
                        SettingsKeys.SyncPathSuggest,
                        "Settings.Reset.Sync.PathSuggest",
                        static () => Flag(AppDefaults.SyncPathSuggestDefault),
                        () => operations.SyncPathSuggest == AppDefaults.SyncPathSuggestDefault,
                        () => operations.SyncPathSuggest = AppDefaults.SyncPathSuggestDefault),
                    Field(
                        SettingsKeys.SyncRecycleOverwritten,
                        "Settings.Reset.Sync.RecycleOverwritten",
                        static () => Flag(AppDefaults.SyncRecycleOverwrittenDefault),
                        () => operations.RecycleOverwritten == AppDefaults.SyncRecycleOverwrittenDefault,
                        () => operations.RecycleOverwritten = AppDefaults.SyncRecycleOverwrittenDefault),
                    Field(
                        SettingsKeys.SyncGitFolders,
                        "Settings.Reset.Sync.GitFolders",
                        static () => SettingsOptions.LabelOf(SettingsOptions.GitFolders, AppDefaults.SyncGitFoldersDefault),
                        () => settings.GetEnum(SettingsKeys.SyncGitFolders, AppDefaults.SyncGitFoldersDefault) == AppDefaults.SyncGitFoldersDefault,
                        () => settings.SetEnum(SettingsKeys.SyncGitFolders, AppDefaults.SyncGitFoldersDefault)),
                ],
                static () =>
                [
                    LocalizationSource.Instance.Get("Settings.Reset.Sync.UntouchedExclusions"),
                    LocalizationSource.Instance.Get("Settings.Reset.Sync.UntouchedGroups"),
                ]),

            new(
                "delete",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Delete.Hint"),
                [
                    Field(
                        SettingsKeys.DeleteConfirm,
                        "Settings.Reset.Delete.Confirm",
                        static () => Flag(AppDefaults.DeleteConfirmDefault),
                        () => operations.ConfirmBeforeDelete == AppDefaults.DeleteConfirmDefault,
                        () => operations.ConfirmBeforeDelete = AppDefaults.DeleteConfirmDefault),
                    Field(
                        SettingsKeys.DeleteMode,
                        "Settings.Reset.Delete.Mode",
                        static () => SettingsOptions.LabelOf(SettingsOptions.DeleteModes, AppDefaults.DeleteModeDefault),
                        () => operations.DeleteMode == AppDefaults.DeleteModeDefault,
                        () => operations.DeleteMode = AppDefaults.DeleteModeDefault),
                ],
                static () => []),

            new(
                "archive",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Archive.Hint"),
                [
                    Field(
                        SettingsKeys.ArchiveCompression,
                        "Settings.Reset.Archive.Compression",
                        static () => SettingsOptions.LabelOf(SettingsOptions.CompressionLevels, AppDefaults.ArchiveCompressionDefault),
                        () => operations.ArchiveCompression == AppDefaults.ArchiveCompressionDefault,
                        () => operations.ArchiveCompression = AppDefaults.ArchiveCompressionDefault),
                    Field(
                        SettingsKeys.ArchiveDeleteOriginal,
                        "Settings.Reset.Archive.DeleteOriginal",
                        static () => Flag(AppDefaults.ArchiveDeleteOriginalDefault),
                        () => operations.DeleteOriginalAfterArchive == AppDefaults.ArchiveDeleteOriginalDefault,
                        () => operations.DeleteOriginalAfterArchive = AppDefaults.ArchiveDeleteOriginalDefault),
                ],
                static () => []),

            new(
                "update",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Update.Hint"),
                [
                    Field(
                        updateKeys.AutomaticCheckEnabled,
                        "Settings.Reset.Update.AutoCheck",
                        static () => Flag(AppDefaults.UpdateAutomaticCheckDefault),
                        () => updater.AutomaticCheckEnabled == AppDefaults.UpdateAutomaticCheckDefault,
                        () => updater.AutomaticCheckEnabled = AppDefaults.UpdateAutomaticCheckDefault),
                    Field(
                        updateKeys.CheckIntervalHours,
                        "Settings.Reset.Update.Interval",
                        static () => $"{AppDefaults.UpdateCheckIntervalHoursDefault}",
                        () => Math.Abs(updater.CheckIntervalHours - AppDefaults.UpdateCheckIntervalHoursDefault) < ScaleTolerance,
                        () => updater.CheckIntervalHours = AppDefaults.UpdateCheckIntervalHoursDefault),
                    Field(
                        updateKeys.ApplyMode,
                        "Settings.Reset.Update.AutoDownload",
                        static () => Flag(AppDefaults.UpdateApplyModeDefault == UpdateApplyMode.Automatic),
                        () => updater.ApplyMode == AppDefaults.UpdateApplyModeDefault,
                        () => updater.AutoInstall = AppDefaults.UpdateApplyModeDefault == UpdateApplyMode.Automatic),
                    Field(
                        updateKeys.AllowFrameworkDependentUpdate,
                        "Settings.Reset.Update.FrameworkDependent",
                        static () => Flag(AppDefaults.UpdateAllowFrameworkDependentDefault),
                        () => updater.AllowFrameworkDependentUpdate == AppDefaults.UpdateAllowFrameworkDependentDefault,
                        () => updater.AllowFrameworkDependentUpdate = AppDefaults.UpdateAllowFrameworkDependentDefault),
                ],
                static () => [LocalizationSource.Instance.Get("Settings.Reset.Update.UntouchedRepo")]),

            new(
                "storage",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Storage.Hint"),
                [],
                static () => []),

            new(
                "mcp",
                static () => LocalizationSource.Instance.Format("Settings.Reset.Mcp.Hint", AppDefaults.McpPortDefault),
                [
                    Field(
                        SettingsKeys.McpEnabled,
                        "Settings.Reset.Mcp.Enabled",
                        static () => Flag(AppDefaults.McpEnabledDefault),
                        () => mcp.Enabled == AppDefaults.McpEnabledDefault,
                        () => mcp.Enabled = AppDefaults.McpEnabledDefault),
                    Field(
                        SettingsKeys.McpAllowMutations,
                        "Settings.Reset.Mcp.AllowMutations",
                        static () => Flag(AppDefaults.McpAllowMutationsDefault),
                        () => mcp.AllowMutations == AppDefaults.McpAllowMutationsDefault,
                        () => mcp.AllowMutations = AppDefaults.McpAllowMutationsDefault),
                    Field(
                        SettingsKeys.McpPort,
                        "Settings.Reset.Mcp.Port",
                        static () => $"{AppDefaults.McpPortDefault}",
                        () => mcp.Port == AppDefaults.McpPortDefault,
                        () => mcp.Port = AppDefaults.McpPortDefault),
                ],
                static () => [LocalizationSource.Instance.Get("Settings.Reset.Mcp.UntouchedToken")]),

            new(
                "agent",
                static () => LocalizationSource.Instance.Get("Settings.Reset.Agent.Hint"),
                [
                    Field(
                        SettingsKeys.AgentEnabled,
                        "Settings.Reset.Agent.Enabled",
                        static () => Flag(AppDefaults.AgentEnabledDefault),
                        () => agent.Enabled == AppDefaults.AgentEnabledDefault,
                        () => agent.Enabled = AppDefaults.AgentEnabledDefault),
                    Field(
                        SettingsKeys.AgentHistoryVisible,
                        "Settings.Reset.Agent.HistoryVisible",
                        static () => Flag(AppDefaults.AgentHistoryVisibleDefault),
                        () => agent.HistoryVisible == AppDefaults.AgentHistoryVisibleDefault,
                        () => agent.HistoryVisible = AppDefaults.AgentHistoryVisibleDefault),
                    Field(
                        SettingsKeys.AgentTranscript,
                        "Settings.Reset.Agent.Transcript",
                        static () => Flag(AppDefaults.AgentTranscriptDefault),
                        () => agent.Transcript == AppDefaults.AgentTranscriptDefault,
                        () => agent.Transcript = AppDefaults.AgentTranscriptDefault),
                    Field(
                        SettingsKeys.AgentBackend,
                        "Settings.Reset.Agent.Backend",
                        static () => SettingsOptions.LabelOf(AppDefaults.AgentBackendDefault),
                        () => agent.Backend == AppDefaults.AgentBackendDefault,
                        () => agent.Backend = AppDefaults.AgentBackendDefault),
                ],
                static () =>
                [
                    LocalizationSource.Instance.Get("Settings.Reset.Agent.UntouchedConsent"),
                    LocalizationSource.Instance.Get("Settings.Reset.Agent.UntouchedModel"),
                    LocalizationSource.Instance.Get("Settings.Reset.Agent.UntouchedEffort"),
                    LocalizationSource.Instance.Get("Settings.Reset.Agent.UntouchedCliPath"),
                ]),
        ];

        EnsureFieldKeysUnique(plans);

        return plans.ToDictionary(plan => plan.SectionKey, StringComparer.Ordinal);
    }

    public static void EnsureExhaustive(SettingsSectionList sections, IReadOnlyDictionary<string, SettingsResetPlan> plans)
    {
        ArgumentNullException.ThrowIfNull(sections);
        ArgumentNullException.ThrowIfNull(plans);

        var missing = sections.Items
            .Select(section => section.Key)
            .Where(key => !plans.ContainsKey(key))
            .ToArray();

        if (missing.Length > 0)
        {
            throw new InvalidOperationException($"Разделы настроек без решения о сбросе: {string.Join(", ", missing)}. Заведите строку в SettingsResetCatalog.Build – в том числе с пустым списком настроек, если сбрасывать нечего.");
        }

        var orphans = plans.Keys
            .Where(key => sections.Items.All(section => section.Key != key))
            .ToArray();

        if (orphans.Length > 0)
        {
            throw new InvalidOperationException($"Решения о сбросе без разделов настроек: {string.Join(", ", orphans)}.");
        }
    }

    private static void EnsureFieldKeysUnique(IReadOnlyList<SettingsResetPlan> plans)
    {
        var duplicates = plans
            .SelectMany(plan => plan.Fields)
            .GroupBy(field => field.Key, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        if (duplicates.Length > 0)
        {
            throw new InvalidOperationException($"Настройки с одинаковым ключом сброса: {string.Join(", ", duplicates)}. Кнопка строки ищется по ключу, поэтому вторая такая настройка сбрасывала бы первую.");
        }
    }

    private static string Flag(bool value)
    {
        return LocalizationSource.Instance.Get(value ? "Settings.Flag.On" : "Settings.Flag.Off");
    }
}
