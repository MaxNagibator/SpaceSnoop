using KeepShell.Updates;
using KeepShell.Updates.Wpf;
using KeepShell.Localization;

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

        SettingsResetField Field(string key, string label, string defaultText, Func<bool> isDefault, Action apply)
        {
            return new(key, label, defaultText, isDefault, apply, onFieldReset);
        }

        SettingsResetPlan[] plans =
        [
            new(
                "appearance",
                Strings.Settings_Appearance_ResetHint,
                [
                    Field(
                        SettingsKeys.UiLanguage,
                        Strings.Settings_Appearance_Language_ResetLabel,
                        Strings.Language_System,
                        () => settings.GetEnum(SettingsKeys.UiLanguage, AppLanguage.System) == AppLanguage.System,
                        () => settings.SetEnum(SettingsKeys.UiLanguage, AppLanguage.System)),
                    Field(
                        SettingsKeys.Theme,
                        Strings.Settings_Reset_Appearance_Theme,
                        AppThemes.SystemDisplayName,
                        () => string.IsNullOrWhiteSpace(theme.PreferredKey)
                              || string.Equals(theme.PreferredKey, AppDefaults.ThemeDefault, StringComparison.OrdinalIgnoreCase),
                        () => theme.Select(AppDefaults.ThemeDefault)),
                    Field(
                        SettingsKeys.FontScale,
                        Strings.Settings_Reset_Appearance_FontScale,
                        $"{FontScaleManager.DefaultScale * 100:F0} %",
                        () => Math.Abs(shell.FontScale - FontScaleManager.DefaultScale) < ScaleTolerance,
                        () => shell.FontScale = FontScaleManager.DefaultScale),
                    Field(
                        SettingsKeys.ShowPageHeader,
                        Strings.Settings_Reset_Appearance_PageHeader,
                        Flag(AppDefaults.ShowPageHeaderDefault),
                        () => shell.ShowPageHeader == AppDefaults.ShowPageHeaderDefault,
                        () => shell.ShowPageHeader = AppDefaults.ShowPageHeaderDefault),
                    Field(
                        SettingsKeys.EnableToastNotifications,
                        Strings.Settings_Reset_Appearance_Toasts,
                        Flag(AppDefaults.ToastNotificationsDefault),
                        () => shell.EnableToastNotifications == AppDefaults.ToastNotificationsDefault,
                        () => shell.EnableToastNotifications = AppDefaults.ToastNotificationsDefault),
                    Field(
                        SettingsKeys.PerformanceHud,
                        Strings.Settings_Reset_Appearance_PerfHud,
                        Flag(AppDefaults.PerformanceHudDefault),
                        () => shell.ShowPerformanceHud == AppDefaults.PerformanceHudDefault,
                        () => shell.ShowPerformanceHud = AppDefaults.PerformanceHudDefault),
                ],
                []),

            new(
                "startup",
                Strings.Settings_Reset_Startup_Hint,
                [
                    Field(
                        SettingsKeys.StartupPage,
                        Strings.Settings_Reset_Startup_Page,
                        SettingsOptions.LabelOf(SettingsOptions.StartupPages, AppDefaults.StartupPageDefault),
                        () => shell.StartupPage == AppDefaults.StartupPageDefault,
                        () => shell.StartupPage = AppDefaults.StartupPageDefault),
                    Field(
                        SettingsKeys.NavCollapsed,
                        Strings.Settings_Reset_Startup_NavCollapsed,
                        Flag(AppDefaults.NavCollapsedDefault),
                        () => shell.NavCollapsed == AppDefaults.NavCollapsedDefault,
                        () => shell.NavCollapsed = AppDefaults.NavCollapsedDefault),
                    Field(
                        SettingsKeys.StartupAdmin,
                        Strings.Settings_Reset_Startup_Admin,
                        SettingsOptions.LabelOf(SettingsOptions.StartupAdminModes, AppDefaults.StartupAdminDefault),
                        () => shell.StartupAdmin == AppDefaults.StartupAdminDefault,
                        () => shell.StartupAdmin = AppDefaults.StartupAdminDefault),
                ],
                []),

            new(
                "scan",
                Strings.Format_Settings_Reset_Scan_Hint(scan.DefaultParallelism, scan.ParallelismCeiling),
                [
                    Field(
                        SettingsKeys.ScanMultithreading,
                        Strings.Settings_Reset_Scan_Multithreading,
                        Flag(AppDefaults.ScanMultithreadingDefault),
                        () => scan.UseMultithreading == AppDefaults.ScanMultithreadingDefault,
                        () => scan.UseMultithreading = AppDefaults.ScanMultithreadingDefault),
                    Field(
                        SettingsKeys.ScanParallelism,
                        Strings.Settings_Reset_Scan_Parallelism,
                        $"{scan.DefaultParallelism}",
                        () => scan.MaxParallelism == scan.DefaultParallelism,
                        () => scan.MaxParallelism = scan.DefaultParallelism),
                    Field(
                        SettingsKeys.ScanMediaAware,
                        Strings.Settings_Reset_Scan_MediaAware,
                        Flag(AppDefaults.ScanMediaAwareDefault),
                        () => scan.MediaAware == AppDefaults.ScanMediaAwareDefault,
                        () => scan.MediaAware = AppDefaults.ScanMediaAwareDefault),
                    Field(
                        SettingsKeys.ScanMftEnabled,
                        Strings.Settings_Reset_Scan_MftEnabled,
                        Flag(AppDefaults.ScanMftEnabledDefault),
                        () => scan.MftEnabled == AppDefaults.ScanMftEnabledDefault,
                        () => scan.MftEnabled = AppDefaults.ScanMftEnabledDefault),
                    Field(
                        SettingsKeys.ScanMftRootOnly,
                        Strings.Settings_Reset_Scan_MftRootOnly,
                        Flag(AppDefaults.ScanMftRootOnlyDefault),
                        () => scan.MftRootOnly == AppDefaults.ScanMftRootOnlyDefault,
                        () => scan.MftRootOnly = AppDefaults.ScanMftRootOnlyDefault),
                    Field(
                        SettingsKeys.ScanMftRawDisk,
                        Strings.Settings_Reset_Scan_MftRawDisk,
                        Flag(AppDefaults.ScanMftRawDiskDefault),
                        () => scan.MftRawDisk == AppDefaults.ScanMftRawDiskDefault,
                        () => scan.MftRawDisk = AppDefaults.ScanMftRawDiskDefault),
                    Field(
                        SettingsKeys.ScanReleaseBeforeRescan,
                        Strings.Settings_Reset_Scan_ReleaseBefore,
                        Flag(AppDefaults.ScanReleaseBeforeRescanDefault),
                        () => scan.ReleaseBeforeRescan == AppDefaults.ScanReleaseBeforeRescanDefault,
                        () => scan.ReleaseBeforeRescan = AppDefaults.ScanReleaseBeforeRescanDefault),
                    Field(
                        SettingsKeys.ScanConfirmRescan,
                        Strings.Settings_Reset_Scan_ConfirmRescan,
                        Flag(AppDefaults.ScanConfirmRescanDefault),
                        () => scan.ConfirmRescan == AppDefaults.ScanConfirmRescanDefault,
                        () => scan.ConfirmRescan = AppDefaults.ScanConfirmRescanDefault),
                    Field(
                        SettingsKeys.ScanReturnMemoryAfterScan,
                        Strings.Settings_Reset_Scan_ReturnMemory,
                        Flag(AppDefaults.ScanReturnMemoryAfterScanDefault),
                        () => scan.ReturnMemoryAfterScan == AppDefaults.ScanReturnMemoryAfterScanDefault,
                        () => scan.ReturnMemoryAfterScan = AppDefaults.ScanReturnMemoryAfterScanDefault),
                    Field(
                        SettingsKeys.ScanIntensity,
                        Strings.Settings_Reset_Scan_Intensity,
                        $"{AppDefaults.IntensityDefault:F0}",
                        () => Math.Abs(scan.Intensity - AppDefaults.IntensityDefault) < ScaleTolerance,
                        () => scan.Intensity = AppDefaults.IntensityDefault),
                    Field(
                        SettingsKeys.ScanRevealFiles,
                        Strings.Settings_Reset_Scan_RevealFiles,
                        Flag(AppDefaults.ScanRevealFilesDefault),
                        () => scan.RevealFiles == AppDefaults.ScanRevealFilesDefault,
                        () => scan.RevealFiles = AppDefaults.ScanRevealFilesDefault),
                ],
                []),

            new(
                "sync",
                Strings.Settings_Reset_Sync_Hint,
                [
                    Field(
                        SettingsKeys.SyncPathSuggest,
                        Strings.Settings_Reset_Sync_PathSuggest,
                        Flag(AppDefaults.SyncPathSuggestDefault),
                        () => operations.SyncPathSuggest == AppDefaults.SyncPathSuggestDefault,
                        () => operations.SyncPathSuggest = AppDefaults.SyncPathSuggestDefault),
                    Field(
                        SettingsKeys.SyncRecycleOverwritten,
                        Strings.Settings_Reset_Sync_RecycleOverwritten,
                        Flag(AppDefaults.SyncRecycleOverwrittenDefault),
                        () => operations.RecycleOverwritten == AppDefaults.SyncRecycleOverwrittenDefault,
                        () => operations.RecycleOverwritten = AppDefaults.SyncRecycleOverwrittenDefault),
                    // TODO: политику git-папок пишет ещё и запрос на странице синхронизации, мимо холдеров,
                    // поэтому кнопка её строки досчитывается только при следующем заходе на страницу настроек:
                    // страница пересобирается, и новая кнопка спрашивает CanExecute заново. Заводить событие
                    // хранилища – когда мимо холдеров начнёт писаться вторая настройка страницы.
                    Field(
                        SettingsKeys.SyncGitFolders,
                        Strings.Settings_Reset_Sync_GitFolders,
                        SettingsOptions.LabelOf(SettingsOptions.GitFolders, AppDefaults.SyncGitFoldersDefault),
                        () => settings.GetEnum(SettingsKeys.SyncGitFolders, AppDefaults.SyncGitFoldersDefault) == AppDefaults.SyncGitFoldersDefault,
                        () => settings.SetEnum(SettingsKeys.SyncGitFolders, AppDefaults.SyncGitFoldersDefault)),
                ],
                [Strings.Settings_Reset_Sync_UntouchedExclusions, Strings.Settings_Reset_Sync_UntouchedGroups]),

            new(
                "delete",
                Strings.Settings_Reset_Delete_Hint,
                [
                    Field(
                        SettingsKeys.DeleteConfirm,
                        Strings.Settings_Reset_Delete_Confirm,
                        Flag(AppDefaults.DeleteConfirmDefault),
                        () => operations.ConfirmBeforeDelete == AppDefaults.DeleteConfirmDefault,
                        () => operations.ConfirmBeforeDelete = AppDefaults.DeleteConfirmDefault),
                    Field(
                        SettingsKeys.DeleteMode,
                        Strings.Settings_Reset_Delete_Mode,
                        SettingsOptions.LabelOf(SettingsOptions.DeleteModes, AppDefaults.DeleteModeDefault),
                        () => operations.DeleteMode == AppDefaults.DeleteModeDefault,
                        () => operations.DeleteMode = AppDefaults.DeleteModeDefault),
                ],
                []),

            new(
                "archive",
                Strings.Settings_Reset_Archive_Hint,
                [
                    Field(
                        SettingsKeys.ArchiveCompression,
                        Strings.Settings_Reset_Archive_Compression,
                        SettingsOptions.LabelOf(SettingsOptions.CompressionLevels, AppDefaults.ArchiveCompressionDefault),
                        () => operations.ArchiveCompression == AppDefaults.ArchiveCompressionDefault,
                        () => operations.ArchiveCompression = AppDefaults.ArchiveCompressionDefault),
                    Field(
                        SettingsKeys.ArchiveDeleteOriginal,
                        Strings.Settings_Reset_Archive_DeleteOriginal,
                        Flag(AppDefaults.ArchiveDeleteOriginalDefault),
                        () => operations.DeleteOriginalAfterArchive == AppDefaults.ArchiveDeleteOriginalDefault,
                        () => operations.DeleteOriginalAfterArchive = AppDefaults.ArchiveDeleteOriginalDefault),
                ],
                []),

            new(
                "update",
                Strings.Settings_Reset_Update_Hint,
                [
                    Field(
                        updateKeys.AutomaticCheckEnabled,
                        Strings.Settings_Reset_Update_AutoCheck,
                        Flag(AppDefaults.UpdateAutomaticCheckDefault),
                        () => updater.AutomaticCheckEnabled == AppDefaults.UpdateAutomaticCheckDefault,
                        () => updater.AutomaticCheckEnabled = AppDefaults.UpdateAutomaticCheckDefault),
                    Field(
                        updateKeys.CheckIntervalHours,
                        Strings.Settings_Reset_Update_Interval,
                        $"{AppDefaults.UpdateCheckIntervalHoursDefault}",
                        () => Math.Abs(updater.CheckIntervalHours - AppDefaults.UpdateCheckIntervalHoursDefault) < ScaleTolerance,
                        () => updater.CheckIntervalHours = AppDefaults.UpdateCheckIntervalHoursDefault),
                    Field(
                        updateKeys.ApplyMode,
                        Strings.Settings_Reset_Update_AutoDownload,
                        Flag(AppDefaults.UpdateApplyModeDefault == UpdateApplyMode.Automatic),
                        () => updater.ApplyMode == AppDefaults.UpdateApplyModeDefault,
                        () => updater.AutoInstall = AppDefaults.UpdateApplyModeDefault == UpdateApplyMode.Automatic),
                    Field(
                        updateKeys.AllowFrameworkDependentUpdate,
                        Strings.Settings_Reset_Update_FrameworkDependent,
                        Flag(AppDefaults.UpdateAllowFrameworkDependentDefault),
                        () => updater.AllowFrameworkDependentUpdate == AppDefaults.UpdateAllowFrameworkDependentDefault,
                        () => updater.AllowFrameworkDependentUpdate = AppDefaults.UpdateAllowFrameworkDependentDefault),
                ],
                [Strings.Settings_Reset_Update_UntouchedRepo]),

            new(
                "storage",
                Strings.Settings_Reset_Storage_Hint,
                [],
                []),

            new(
                "mcp",
                Strings.Format_Settings_Reset_Mcp_Hint(AppDefaults.McpPortDefault),
                [
                    Field(
                        SettingsKeys.McpEnabled,
                        Strings.Settings_Reset_Mcp_Enabled,
                        Flag(AppDefaults.McpEnabledDefault),
                        () => mcp.Enabled == AppDefaults.McpEnabledDefault,
                        () => mcp.Enabled = AppDefaults.McpEnabledDefault),
                    Field(
                        SettingsKeys.McpAllowMutations,
                        Strings.Settings_Reset_Mcp_AllowMutations,
                        Flag(AppDefaults.McpAllowMutationsDefault),
                        () => mcp.AllowMutations == AppDefaults.McpAllowMutationsDefault,
                        () => mcp.AllowMutations = AppDefaults.McpAllowMutationsDefault),
                    Field(
                        SettingsKeys.McpPort,
                        Strings.Settings_Reset_Mcp_Port,
                        $"{AppDefaults.McpPortDefault}",
                        () => mcp.Port == AppDefaults.McpPortDefault,
                        () => mcp.Port = AppDefaults.McpPortDefault),
                ],
                [Strings.Settings_Reset_Mcp_UntouchedToken]),

            new(
                "agent",
                Strings.Settings_Reset_Agent_Hint,
                [
                    Field(
                        SettingsKeys.AgentEnabled,
                        Strings.Settings_Reset_Agent_Enabled,
                        Flag(AppDefaults.AgentEnabledDefault),
                        () => agent.Enabled == AppDefaults.AgentEnabledDefault,
                        () => agent.Enabled = AppDefaults.AgentEnabledDefault),
                    Field(
                        SettingsKeys.AgentHistoryVisible,
                        Strings.Settings_Reset_Agent_HistoryVisible,
                        Flag(AppDefaults.AgentHistoryVisibleDefault),
                        () => agent.HistoryVisible == AppDefaults.AgentHistoryVisibleDefault,
                        () => agent.HistoryVisible = AppDefaults.AgentHistoryVisibleDefault),
                    Field(
                        SettingsKeys.AgentTranscript,
                        Strings.Settings_Reset_Agent_Transcript,
                        Flag(AppDefaults.AgentTranscriptDefault),
                        () => agent.Transcript == AppDefaults.AgentTranscriptDefault,
                        () => agent.Transcript = AppDefaults.AgentTranscriptDefault),
                    Field(
                        SettingsKeys.AgentBackend,
                        Strings.Settings_Reset_Agent_Backend,
                        SettingsOptions.LabelOf(AppDefaults.AgentBackendDefault),
                        () => agent.Backend == AppDefaults.AgentBackendDefault,
                        () => agent.Backend = AppDefaults.AgentBackendDefault),
                ],
                [Strings.Settings_Reset_Agent_UntouchedConsent, Strings.Settings_Reset_Agent_UntouchedModel, Strings.Settings_Reset_Agent_UntouchedEffort, Strings.Settings_Reset_Agent_UntouchedCliPath]),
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
            throw new InvalidOperationException($"Settings sections without a reset policy: {string.Join(", ", missing)}. Add a row in SettingsResetCatalog.Build, with an empty list if there are no settings to reset.");
        }

        var orphans = plans.Keys
            .Where(key => sections.Items.All(section => section.Key != key))
            .ToArray();

        if (orphans.Length > 0)
        {
            throw new InvalidOperationException($"Reset policies without settings sections: {string.Join(", ", orphans)}.");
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
            throw new InvalidOperationException($"Duplicate settings reset keys: {string.Join(", ", duplicates)}. A row is looked up by key, so the button for a later row would reset the first one.");
        }
    }

    private static string Flag(bool value)
    {
        return value ? Strings.Settings_Flag_On : Strings.Settings_Flag_Off;
    }
}
