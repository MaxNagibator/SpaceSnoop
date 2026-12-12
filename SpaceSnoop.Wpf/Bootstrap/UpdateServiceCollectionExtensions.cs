using KeepShell.Updates;
using KeepShell.Updates.Wpf;
using Microsoft.Extensions.DependencyInjection;

namespace SpaceSnoop.Wpf.Bootstrap;

public static class UpdateSetup
{
    public static UpdateSettingsKeys SettingsKeys { get; } = new();

    public static IServiceCollection AddSpaceSnoopUpdates(this IServiceCollection services, ISettingsStore settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(settings);

        MigrateLegacySettings(settings);

        var environment = UpdateEnvironment.FromEntryAssembly();
        var options = CreateOptions(UpdateEnvironment.ResolveRepositorySlug(AppInfo.RepoSlug));

        services.AddSingleton(SettingsKeys);
        services.AddKeepShellUpdateSettings(SettingsKeys);
        services.AddKeepShellUpdates(environment, options, UpdateDeliveryMode.SingleFileSwap);
        services.AddSingleton<GitHubReleaseSource>();
        services.AddSingleton<IReleaseSource, LocalizedReleaseSource>();
        services.AddSingleton<UpdateBackgroundService>();
        services.AddSingleton<UpdateBannerViewModel>();
        services.AddSingleton<UpdateSettingsSectionViewModel>();

        return services;
    }

    public static UpdateOptions CreateOptions(string repositorySlug = AppInfo.RepoSlug)
    {
        return new()
        {
            RepositorySlug = repositorySlug,
            UserAgent = AppInfo.Name,
            AutomaticCheckEnabled = AppDefaults.UpdateAutomaticCheckDefault,
            CheckInterval = TimeSpan.FromHours(AppDefaults.UpdateCheckIntervalHoursDefault),
            ApplyMode = AppDefaults.UpdateApplyModeDefault,
            AllowFrameworkDependentUpdate = AppDefaults.UpdateAllowFrameworkDependentDefault,
            Check = CreateCheckOptions(),
        };
    }

    public static UpdateCheckOptions CreateCheckOptions()
    {
        return new()
        {
            AssetNaming = new()
            {
                ProductPrefix = $"{AppInfo.ReleaseAssetProduct}-v",
                PortableMarker = "-portable",
                IncludeArchitecture = false,
                Extensions = [".exe", ".zip"],
                PortableExtensions = [".zip"],
            },
            ChecksumsAssetName = "SHA256SUMS.txt",
            RuntimeAssetName = null,
        };
    }

    public static void MigrateLegacySettings(ISettingsStore settings, UpdateSettingsKeys? keys = null)
    {
        ArgumentNullException.ThrowIfNull(settings);

        keys ??= SettingsKeys;

        var legacyCheck = settings.GetStringValue(Storage.SettingsKeys.UpdateCheckOnStartup);
        if (!string.IsNullOrWhiteSpace(legacyCheck))
        {
            if (string.IsNullOrWhiteSpace(settings.GetStringValue(keys.AutomaticCheckEnabled)))
            {
                settings.SetBool(
                    keys.AutomaticCheckEnabled,
                    settings.GetBool(Storage.SettingsKeys.UpdateCheckOnStartup, AppDefaults.UpdateAutomaticCheckDefault));
            }

            settings.SetValue(Storage.SettingsKeys.UpdateCheckOnStartup, string.Empty);
        }

        var legacyAutoDownload = settings.GetStringValue(Storage.SettingsKeys.UpdateAutoDownload);
        if (!string.IsNullOrWhiteSpace(legacyAutoDownload))
        {
            if (string.IsNullOrWhiteSpace(settings.GetStringValue(keys.ApplyMode)))
            {
                var mode = settings.GetBool(Storage.SettingsKeys.UpdateAutoDownload)
                    ? UpdateApplyMode.Automatic
                    : UpdateApplyMode.Notify;

                settings.SetEnum(keys.ApplyMode, mode);
            }

            settings.SetValue(Storage.SettingsKeys.UpdateAutoDownload, string.Empty);
        }

        var legacyRepository = settings.GetStringValue(Storage.SettingsKeys.UpdateRepository);
        if (!string.IsNullOrWhiteSpace(legacyRepository))
        {
            var trimmed = legacyRepository.Trim();

            if (string.IsNullOrWhiteSpace(settings.GetStringValue(keys.RepositoryOverride))
                && !string.Equals(trimmed, AppInfo.RepoSlug, StringComparison.OrdinalIgnoreCase)
                && UpdateRepository.IsValidSlug(trimmed))
            {
                settings.SetValue(keys.RepositoryOverride, trimmed);
            }

            settings.SetValue(Storage.SettingsKeys.UpdateRepository, string.Empty);
        }

        var legacyDismissed = settings.GetStringValue(Storage.SettingsKeys.UpdateDismissedVersion);
        if (!string.IsNullOrWhiteSpace(legacyDismissed))
        {
            var trimmed = legacyDismissed.Trim();

            if (string.IsNullOrWhiteSpace(settings.GetStringValue(keys.SkippedVersion))
                && UpdateVersioning.TryParseTag(trimmed, out var parsed))
            {
                settings.SetValue(keys.SkippedVersion, parsed.ToString());
            }

            settings.SetValue(Storage.SettingsKeys.UpdateDismissedVersion, string.Empty);
        }
    }
}
