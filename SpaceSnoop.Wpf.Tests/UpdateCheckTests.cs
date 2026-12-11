using KeepShell.Bootstrap;
using KeepShell.Services;
using KeepShell.Services.Modal;
using KeepShell.Services.Platform;
using KeepShell.Testing;
using KeepShell.Updates;
using KeepShell.Updates.Wpf;
using Microsoft.Extensions.Logging.Abstractions;
using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Bootstrap.Storage;
using SpaceSnoop.Wpf.Localization;
using SpaceSnoop.Wpf.ViewModels;
using SpaceSnoop.Wpf.ViewModels.Settings;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
public class UpdateCheckTests
{
    [TestCase("2.8", "2.8.0")]
    [TestCase("2.8.95", "2.8.95")]
    [TestCase("2.8.95.0", "2.8.95")]
    public void Подтверждение_установки_показывает_три_части_сохранённой_версии(string storedVersion, string expected)
    {
        var pending = new PendingUpdate(storedVersion, string.Empty, string.Empty, string.Empty);
        var confirm = UpdatePresentation.ConfirmReady(pending);

        Assert.That(confirm.Lines[0].PlainText, Is.EqualTo(Strings.Format_UpdateBanner_ConfirmReadyLine(expected)));
    }

    [TestCase("v2.8.94", "MaxNagibator/SpaceSnoop", false, true)]
    [TestCase("v2.8.94", "TheVSAKeeper/SpaceSnoop", false, true)]
    [TestCase("v2.8.85", "MaxNagibator/SpaceSnoop", false, false)]
    [TestCase("v2.8.94", "AnotherOwner/SpaceSnoop", false, false)]
    [TestCase("v2.8.94-preview", "MaxNagibator/SpaceSnoop", true, false)]
    public void История_подставляет_перевод_по_версии_своего_релиза(string tag, string repository, bool prerelease, bool translated)
    {
        const string body = "## Изменения\n\n### Обновления\n\n- Исходные заметки";
        var release = new ReleaseInfo(tag, $"https://github.com/{repository}/releases/tag/{tag}", body, prerelease, false, []);

        var result = LocalizedReleaseSource.AddEnglishNotes(release);

        Assert.That(result.Body, translated ? Does.StartWith("## Changes\n\n### Updates") : Is.EqualTo(body));
        Assert.That(result.Body, Does.EndWith(body));
        Assert.That(LocalizedReleaseSource.AddEnglishNotes(result), Is.SameAs(result));
    }

    [TestCase("pl-PL", "Polish notes")]
    [TestCase("ru-RU", "Original notes")]
    [TestCase("de-DE", "### Updates")]
    public void История_выбирает_раздел_по_культуре_с_откатом_на_английский(string tag, string expected)
    {
        const string body = "## Изменения\n\nOriginal notes\n\n## Changes [pl]\n\nPolish notes";
        var release = new ReleaseInfo("v2.8.94", "https://github.com/TheVSAKeeper/SpaceSnoop/releases/tag/v2.8.94", body, false, false, []);

        var result = LocalizedReleaseSource.AddEnglishNotes(release);

        Assert.That(ReleaseChangelog.ExtractChanges(result.Body, CultureInfo.GetCultureInfo(tag)), Does.StartWith(expected));
    }

    [Test]
    public void Миграция_настроек_обновления_переносит_старые_ключи_и_не_перезаписывает_повторно()
    {
        ISettingsStore settings = new MemorySettings();
        settings.SetBool(SettingsKeys.UpdateCheckOnStartup, false);
        settings.SetBool(SettingsKeys.UpdateAutoDownload, true);
        settings.SetValue(SettingsKeys.UpdateRepository, "TheVSAKeeper/SpaceSnoop");
        settings.SetValue(SettingsKeys.UpdateDismissedVersion, "v2.8.93");

        UpdateSetup.MigrateLegacySettings(settings);

        var keys = UpdateSetup.SettingsKeys;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.GetBool(keys.AutomaticCheckEnabled, true), Is.False);
            Assert.That(settings.GetEnum(keys.ApplyMode, UpdateApplyMode.Notify), Is.EqualTo(UpdateApplyMode.Automatic));
            Assert.That(settings.GetStringValue(keys.RepositoryOverride), Is.EqualTo("TheVSAKeeper/SpaceSnoop"));
            Assert.That(settings.GetStringValue(keys.SkippedVersion), Is.EqualTo("2.8.93.0"));
            Assert.That(settings.GetStringValue(SettingsKeys.UpdateCheckOnStartup), Is.Empty);
            Assert.That(settings.GetStringValue(SettingsKeys.UpdateAutoDownload), Is.Empty);
            Assert.That(settings.GetStringValue(SettingsKeys.UpdateRepository), Is.Empty);
            Assert.That(settings.GetStringValue(SettingsKeys.UpdateDismissedVersion), Is.Empty);
        }

        settings.SetBool(keys.AutomaticCheckEnabled, true);
        settings.SetEnum(keys.ApplyMode, UpdateApplyMode.Notify);
        UpdateSetup.MigrateLegacySettings(settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.GetBool(keys.AutomaticCheckEnabled, false), Is.True);
            Assert.That(settings.GetEnum(keys.ApplyMode, UpdateApplyMode.Automatic), Is.EqualTo(UpdateApplyMode.Notify));
        }
    }

    [Test]
    public void Миграция_репозитория_равного_умолчанию_оставляет_переопределение_пустым()
    {
        ISettingsStore settings = new MemorySettings();
        settings.SetValue(SettingsKeys.UpdateRepository, AppInfo.RepoSlug);

        UpdateSetup.MigrateLegacySettings(settings);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(settings.GetStringValue(UpdateSetup.SettingsKeys.RepositoryOverride), Is.Null);
            Assert.That(settings.GetStringValue(SettingsKeys.UpdateRepository), Is.Empty);
        }
    }

    [Test]
    public void По_умолчанию_разрешено_обновление_сборки_без_встроенного_dotnet()
    {
        var options = UpdateSetup.CreateOptions();
        ISettingsStore store = new MemorySettings();
        var updateSettings = new SettingsStoreUpdateSettings(store, options, UpdateSetup.SettingsKeys);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(options.AllowFrameworkDependentUpdate, Is.True);
            Assert.That(updateSettings.AllowFrameworkDependentUpdate, Is.True);
        }

        updateSettings.AllowFrameworkDependentUpdate = false;
        Assert.That(updateSettings.AllowFrameworkDependentUpdate, Is.False);
    }

    [Test]
    public void Продукт_ассета_зависит_от_целевой_платформы()
    {
#if NET11_0_OR_GREATER
        const string expected = "SpaceSnoop-Net11";
#else
        const string expected = "SpaceSnoop";
#endif
        Assert.That(AppInfo.ReleaseAssetProduct, Is.EqualTo(expected));
    }

    [TestCase("SpaceSnoop-v", false, "SpaceSnoop-v2.9.0.exe", TestName = "Net10 FD выбирает exe")]
    [TestCase("SpaceSnoop-v", true, "SpaceSnoop-v2.9.0-portable.zip", TestName = "Net10 portable выбирает zip")]
    [TestCase("SpaceSnoop-Net11-v", false, "SpaceSnoop-Net11-v2.9.0.exe", TestName = "Net11 FD выбирает exe")]
    [TestCase("SpaceSnoop-Net11-v", true, "SpaceSnoop-Net11-v2.9.0-portable.zip", TestName = "Net11 portable выбирает zip")]
    public void Подбор_ассета_по_имени_выбирает_свою_редакцию_и_ветку_dotnet(
        string productPrefix,
        bool selfContained,
        string expectedAsset)
    {
        var release = new ReleaseInfo(
            "v2.9.0",
            "https://github.com/MaxNagibator/SpaceSnoop/releases/tag/v2.9.0",
            string.Empty,
            false,
            false,
            [
                new("SpaceSnoop-v2.9.0.zip", "https://example.test/10zip", 4_000_000),
                new("SpaceSnoop-v2.9.0.exe", "https://example.test/1", 10_000_000),
                new("SpaceSnoop-v2.9.0-portable.zip", "https://example.test/2", 60_000_000),
                new("SpaceSnoop-Net11-v2.9.0.zip", "https://example.test/11zip", 4_000_000),
                new("SpaceSnoop-Net11-v2.9.0.exe", "https://example.test/3", 10_000_000),
                new("SpaceSnoop-Net11-v2.9.0-portable.zip", "https://example.test/4", 60_000_000),
                new("SHA256SUMS.txt", "https://example.test/sums", 512),
            ],
            "SpaceSnoop 2.9.0",
            DateTimeOffset.UtcNow);

        var options = new AssetNamingOptions
        {
            ProductPrefix = productPrefix,
            PortableMarker = "-portable",
            IncludeArchitecture = false,
            Extensions = [".exe", ".zip"],
            PortableExtensions = [".zip"],
        };

        var variant = AssetNaming.Select(release, UpdateKind.SingleFile, "x64", selfContained, options);

        Assert.That(variant?.AssetName, Is.EqualTo(expectedAsset));
    }

    [TestCase(10, false, "SpaceSnoop-v2.9.0.zip")]
    [TestCase(10, true, "SpaceSnoop-v2.9.0-portable.zip")]
    [TestCase(11, false, "SpaceSnoop-Net11-v2.9.0.zip")]
    [TestCase(11, true, "SpaceSnoop-Net11-v2.9.0-portable.zip")]
    public async Task Манифест_обновления_выбирает_вариант_по_мажорной_версии_dotnet(
        int runtimeMajor,
        bool selfContained,
        string expectedAsset)
    {
        const string hash10Fd = "1111111111111111111111111111111111111111111111111111111111111111";
        const string hash10Sc = "2222222222222222222222222222222222222222222222222222222222222222";
        const string hash11Fd = "3333333333333333333333333333333333333333333333333333333333333333";
        const string hash11Sc = "4444444444444444444444444444444444444444444444444444444444444444";

        var manifestJson = $$"""
            {
              "version": "2.9.0",
              "variants": [
                { "kind": "SingleFile", "arch": "x64", "selfContained": false, "runtimeMajor": 10, "asset": "SpaceSnoop-v2.9.0.zip", "sha256": "{{hash10Fd}}", "size": 1000 },
                { "kind": "SingleFile", "arch": "x64", "selfContained": true, "runtimeMajor": 10, "asset": "SpaceSnoop-v2.9.0-portable.zip", "sha256": "{{hash10Sc}}", "size": 2000 },
                { "kind": "SingleFile", "arch": "x64", "selfContained": false, "runtimeMajor": 11, "asset": "SpaceSnoop-Net11-v2.9.0.zip", "sha256": "{{hash11Fd}}", "size": 1000 },
                { "kind": "SingleFile", "arch": "x64", "selfContained": true, "runtimeMajor": 11, "asset": "SpaceSnoop-Net11-v2.9.0-portable.zip", "sha256": "{{hash11Sc}}", "size": 2000 }
              ]
            }
            """;

        var release = new ReleaseInfo(
            "v2.9.0",
            "https://github.com/MaxNagibator/SpaceSnoop/releases/tag/v2.9.0",
            "## Изменения\n### Обновления\n- Добавлен выбор по версии .NET.",
            false,
            false,
            [
                new("SpaceSnoop-v2.9.0.exe", "https://example.test/10exe", 3000),
                new("SpaceSnoop-v2.9.0.zip", "https://example.test/10fd", 1000),
                new("SpaceSnoop-v2.9.0-portable.zip", "https://example.test/10sc", 2000),
                new("SpaceSnoop-Net11-v2.9.0.exe", "https://example.test/11exe", 3000),
                new("SpaceSnoop-Net11-v2.9.0.zip", "https://example.test/11fd", 1000),
                new("SpaceSnoop-Net11-v2.9.0-portable.zip", "https://example.test/11sc", 2000),
                new(ReleaseManifest.AssetName, "https://example.test/manifest", manifestJson.Length),
            ],
            "SpaceSnoop 2.9.0",
            DateTimeOffset.UtcNow);

        var source = new FakeReleaseSource([release], manifestJson);
        var environment = new UpdateEnvironment(UpdateKind.SingleFile, selfContained, new Version(2, 8, 93), runtimeMajor, @"C:\app\SpaceSnoop.exe", "x64");
        var checker = new UpdateChecker(source, environment, UpdateSetup.CreateCheckOptions());

        var candidate = await checker.CheckAsync(null, CancellationToken.None);

        Assert.That(candidate, Is.Not.Null);
        Assert.That(candidate!.Variant.AssetName, Is.EqualTo(expectedAsset));
    }

    [TestCase("SpaceSnoop-v9.9.0.exe")]
    [TestCase("SpaceSnoop-v9.9.0.zip")]
    public async Task Пилюля_обновления_показывает_статус_и_завершает_приложение_после_загрузки(string asset)
    {
        var tempDir = CreateTempDir();
        try
        {
            byte[] executable = [1, 2, 3, 4, 5];
            var payload = Path.GetExtension(asset) == ".zip" ? ZipExecutable(executable) : executable;
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(payload));
            var exePath = Path.Combine(tempDir, "SpaceSnoop.Wpf.exe");
            await File.WriteAllBytesAsync(exePath, [9, 9]);

            var manifestJson = $$"""
                {
                  "version": "9.9.0",
                  "variants": [
                    { "kind": "SingleFile", "arch": "x64", "selfContained": false, "runtimeMajor": 10, "asset": "{{asset}}", "sha256": "{{sha256}}", "size": {{payload.Length}} }
                  ]
                }
                """;

            var release = new ReleaseInfo(
                "v9.9.0",
                "https://github.com/MaxNagibator/SpaceSnoop/releases/tag/v9.9.0",
                "## Изменения\n### Обновления\n- Новая версия.",
                false,
                false,
                [
                    new(asset, "https://example.test/990", payload.Length),
                    new(ReleaseManifest.AssetName, "https://example.test/manifest", manifestJson.Length),
                ],
                "SpaceSnoop 9.9.0",
                DateTimeOffset.UtcNow);

            var source = new FakeReleaseSource([release], manifestJson, payload);
            var env = new UpdateEnvironment(UpdateKind.SingleFile, false, new Version(2, 8, 93), 10, exePath, "x64");
            ISettingsStore store = new MemorySettings();
            var options = UpdateSetup.CreateOptions();
            var updateSettings = new SettingsStoreUpdateSettings(store, options, UpdateSetup.SettingsKeys);
            var coordinator = new UpdateCoordinator(
                new UpdateChecker(source, env, options.Check),
                new SingleFileSwapInstaller(new UpdateDownloader(source), env),
                updateSettings,
                env);

            var openedDetails = false;
            var dialogs = new NoopDialogs(show: vm =>
            {
                if (vm is UpdateDetailsDialogViewModel details)
                {
                    openedDetails = true;
                    details.ChoosePrimaryCommand.Execute(null);
                }

                return true;
            });
            var lifetime = new FakeApplicationLifetime();
            using var banner = new UpdateBannerViewModel(
                coordinator,
                env,
                dialogs,
                new FakeUiDispatcher(),
                new FakeShellLauncher(),
                lifetime,
                NullLogger<UpdateBannerViewModel>.Instance);

            var found = await coordinator.CheckAsync(manual: true, CancellationToken.None);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(found, Is.True);
                Assert.That(banner.IsPillVisible, Is.True);
                Assert.That(banner.PillText, Is.EqualTo(Strings.Format_UpdateBanner_Available("9.9.0")));
            }

            await banner.PrimaryActionCommand.ExecuteAsync(null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(openedDetails, Is.True);
                Assert.That(coordinator.Stage, Is.EqualTo(UpdateStage.ReadyToApply));
                Assert.That(coordinator.Pending?.Sha256, Is.EqualTo(Convert.ToHexStringLower(SHA256.HashData(executable))).IgnoreCase);
                Assert.That(Path.GetFileName(coordinator.Pending?.StagedPath), Is.EqualTo("SpaceSnoop-v9.9.0.exe"));
                Assert.That(banner.PillText, Is.EqualTo(Strings.UpdateBanner_ReadyToApply));
                Assert.That(lifetime.ShutdownCalls, Is.EqualTo(1));
            }

            banner.SkipCommand.Execute(null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(banner.IsPillVisible, Is.False);
                Assert.That(updateSettings.SkippedVersion, Is.EqualTo("9.9.0.0"));
                Assert.That(coordinator.Pending, Is.Null);
            }
        }
        finally
        {
            TryDeleteDir(tempDir);
        }
    }

    [Test]
    public async Task Секция_настроек_обновления_автосохраняет_параметры_и_отменяет_активную_загрузку()
    {
        var tempDir = CreateTempDir();
        try
        {
            var exePath = Path.Combine(tempDir, "SpaceSnoop.Wpf.exe");
            await File.WriteAllBytesAsync(exePath, [1, 2]);

            var payload = new byte[16];
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(payload));
            var manifestJson = $$"""
                {
                  "version": "9.9.0",
                  "variants": [
                    { "kind": "SingleFile", "arch": "x64", "selfContained": false, "runtimeMajor": 10, "asset": "SpaceSnoop-v9.9.0.exe", "sha256": "{{sha256}}", "size": {{payload.Length}} }
                  ]
                }
                """;

            var release = new ReleaseInfo(
                "v9.9.0",
                "https://github.com/MaxNagibator/SpaceSnoop/releases/tag/v9.9.0",
                string.Empty,
                false,
                false,
                [
                    new("SpaceSnoop-v9.9.0.exe", "https://example.test/990", payload.Length),
                    new(ReleaseManifest.AssetName, "https://example.test/manifest", manifestJson.Length),
                ],
                "SpaceSnoop 9.9.0",
                DateTimeOffset.UtcNow);

            var source = new FakeReleaseSource([release], manifestJson, payload)
            {
                WaitOnDownload = true,
            };

            var env = new UpdateEnvironment(UpdateKind.SingleFile, false, new Version(2, 8, 93, 0), 10, exePath, "x64");
            ISettingsStore store = new MemorySettings();
            var options = UpdateSetup.CreateOptions();
            var keys = UpdateSetup.SettingsKeys;
            var updateSettings = new SettingsStoreUpdateSettings(store, options, keys);
            var coordinator = new UpdateCoordinator(
                new UpdateChecker(source, env, options.Check),
                new SingleFileSwapInstaller(new UpdateDownloader(source), env),
                updateSettings,
                env);

            var dialogs = new NoopDialogs(show: vm =>
            {
                if (vm is UpdateDetailsDialogViewModel details)
                {
                    details.ChoosePrimaryCommand.Execute(null);
                }

                return true;
            });
            using var section = new UpdateSettingsSectionViewModel(
                updateSettings,
                coordinator,
                options,
                env,
                store,
                keys,
                dialogs,
                new FakeUiDispatcher(),
                new FakeShellLauncher(),
                new FakeApplicationLifetime(),
                NullLogger<UpdateSettingsSectionViewModel>.Instance);

            section.AutoInstall = true;
            section.SetRepositoryPresetCommand.Execute("TheVSAKeeper/SpaceSnoop");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(updateSettings.ApplyMode, Is.EqualTo(UpdateApplyMode.Automatic));
                Assert.That(updateSettings.RepositoryOverride, Is.EqualTo("TheVSAKeeper/SpaceSnoop"));
                Assert.That(section.IsRepositoryOverrideValid, Is.True);
            }

            section.SetRepositoryPresetCommand.Execute(AppInfo.RepoSlug);
            Assert.That(updateSettings.RepositoryOverride, Is.Null);

            updateSettings.AutomaticCheckEnabled = false;
            updateSettings.Save();
            Assert.That(section.AutomaticCheckEnabled, Is.False);

            updateSettings.AutomaticCheckEnabled = true;
            updateSettings.Save();

            await coordinator.CheckAsync(manual: true, CancellationToken.None);
            Assert.That(section.CurrentVersionText, Is.EqualTo(Strings.Format_Settings_Update_CurrentVersion("2.8.93", 10)));
            Assert.That(section.StatusText, Is.EqualTo(Strings.Format_Settings_Update_StatusAvailable("9.9.0")));
            var installTask = section.InstallUpdateCommand.ExecuteAsync(null);
            await source.DownloadEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));

            await section.CancelDownloadCommand.ExecuteAsync(null);
            await installTask;

            Assert.That(dialogs.LastErrorMessage, Is.Null);
            Assert.That(coordinator.Stage, Is.EqualTo(UpdateStage.Available));
            Assert.That(coordinator.Pending, Is.Null);
        }
        finally
        {
            TryDeleteDir(tempDir);
        }
    }

    [TestCase("9.9.0")]
    [TestCase("9.9.0.0")]
    public async Task Восстановленный_выпуск_готов_к_установке_после_повторной_проверки(string storedVersion)
    {
        var tempDir = CreateTempDir();
        try
        {
            var exePath = Path.Combine(tempDir, "SpaceSnoop.Wpf.exe");
            await File.WriteAllBytesAsync(exePath, [1, 2]);
            var stagingDir = UpdateEnvironment.GetStagingDirectory(exePath);
            Directory.CreateDirectory(stagingDir);
            var stagedPath = Path.Combine(stagingDir, "SpaceSnoop-v9.9.0.exe");
            await File.WriteAllBytesAsync(stagedPath, [3, 4]);
            PendingUpdateStore.Save(
                stagingDir,
                new PendingUpdate(storedVersion, stagedPath, exePath, Convert.ToHexStringLower(SHA256.HashData([3, 4]))),
                NullLogger.Instance);

            ISettingsStore store = new MemorySettings();
            var options = UpdateSetup.CreateOptions();
            var updateSettings = new SettingsStoreUpdateSettings(store, options, UpdateSetup.SettingsKeys);
            var env = new UpdateEnvironment(UpdateKind.SingleFile, false, new Version(2, 8, 93), 10, exePath, "x64");
            var manifest = new
            {
                version = "9.9.0",
                variants = new[] { new { kind = "SingleFile", arch = "x64", selfContained = false, runtimeMajor = 10,
                    asset = "SpaceSnoop-v9.9.0.exe", sha256 = Convert.ToHexStringLower(SHA256.HashData([3, 4])), size = 2 } },
            };
            var release = new ReleaseInfo("v9.9.0", "https://example.test/release", "", false, false,
                [new("SpaceSnoop-v9.9.0.exe", "https://example.test/file", 2), new(ReleaseManifest.AssetName, "https://example.test/manifest", 1)]);
            var source = new FakeReleaseSource([release], System.Text.Json.JsonSerializer.Serialize(manifest));
            var coordinator = new UpdateCoordinator(
                new UpdateChecker(source, env, options.Check),
                new SingleFileSwapInstaller(new UpdateDownloader(source), env),
                updateSettings,
                env);

            using var service = new UpdateBackgroundService(
                coordinator,
                env,
                updateSettings,
                store,
                NullLogger<UpdateBackgroundService>.Instance,
                TimeProvider.System,
                TimeSpan.FromMinutes(10));

            service.Start();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(coordinator.Stage, Is.EqualTo(UpdateStage.ReadyToApply));
                Assert.That(coordinator.Pending?.Version, Is.EqualTo(storedVersion));
            }

            string? action = null;
            var lifetime = new FakeApplicationLifetime();
            var dialogs = new NoopDialogs(show: vm =>
            {
                var details = (UpdateDetailsDialogViewModel)vm;
                action = details.PrimaryActionText;
                details.ChoosePrimaryCommand.Execute(null);
                return true;
            });
            using var section = new UpdateSettingsSectionViewModel(updateSettings, coordinator, options, env, store,
                UpdateSetup.SettingsKeys, dialogs, new FakeUiDispatcher(), new FakeShellLauncher(), lifetime,
                NullLogger<UpdateSettingsSectionViewModel>.Instance);
            Assert.That(await coordinator.CheckAsync(true, CancellationToken.None), Is.True);
            Assert.That(section.StatusText, Is.EqualTo(Strings.Format_Settings_Update_StatusPendingExit("9.9.0")));
            await section.InstallUpdateCommand.ExecuteAsync(null);
            Assert.That(action, Is.EqualTo(UpdateDetailsDialogViewModel.ForCandidate(coordinator.Candidate!, env.CurrentVersion,
                UpdateDeliveryMode.SingleFileSwap, true).PrimaryActionText));
            Assert.That(lifetime.ShutdownCalls, Is.EqualTo(1));
            Assert.That(source.DownloadEntered.Task.IsCompleted, Is.False);
            await service.StopAsync();
        }
        finally
        {
            TryDeleteDir(tempDir);
        }
    }

    [Test]
    public async Task Повторная_установка_работает_после_отмены_закрытия_и_прерванной_загрузки()
    {
        var tempDir = CreateTempDir();
        try
        {
            var exePath = Path.Combine(tempDir, "SpaceSnoop.Wpf.exe");
            await File.WriteAllBytesAsync(exePath, [1, 2]);

            var payload = new byte[] { 5, 6, 7, 8 };
            var sha256 = Convert.ToHexStringLower(SHA256.HashData(payload));
            var manifestJson = $$"""
                {
                  "version": "9.9.0",
                  "variants": [
                    { "kind": "SingleFile", "arch": "x64", "selfContained": false, "runtimeMajor": 10, "asset": "SpaceSnoop-v9.9.0.exe", "sha256": "{{sha256}}", "size": {{payload.Length}} }
                  ]
                }
                """;

            var release = new ReleaseInfo(
                "v9.9.0",
                "https://github.com/MaxNagibator/SpaceSnoop/releases/tag/v9.9.0",
                string.Empty,
                false,
                false,
                [
                    new("SpaceSnoop-v9.9.0.exe", "https://example.test/990", payload.Length),
                    new(ReleaseManifest.AssetName, "https://example.test/manifest", manifestJson.Length),
                ],
                "SpaceSnoop 9.9.0",
                DateTimeOffset.UtcNow);

            var source = new FakeReleaseSource([release], manifestJson, payload)
            {
                WaitOnDownload = true,
            };

            var env = new UpdateEnvironment(UpdateKind.SingleFile, false, new Version(2, 8, 93), 10, exePath, "x64");
            ISettingsStore store = new MemorySettings();
            var options = UpdateSetup.CreateOptions();
            var keys = UpdateSetup.SettingsKeys;
            var updateSettings = new SettingsStoreUpdateSettings(store, options, keys);
            var coordinator = new UpdateCoordinator(
                new UpdateChecker(source, env, options.Check),
                new SingleFileSwapInstaller(new UpdateDownloader(source), env),
                updateSettings,
                env);

            var lifetime = new FakeApplicationLifetime();
            using var section = new UpdateSettingsSectionViewModel(
                updateSettings,
                coordinator,
                options,
                env,
                store,
                keys,
                new NoopDialogs(show: vm =>
                {
                    if (vm is UpdateDetailsDialogViewModel details)
                    {
                        details.ChoosePrimaryCommand.Execute(null);
                    }

                    return true;
                }),
                new FakeUiDispatcher(),
                new FakeShellLauncher(),
                lifetime,
                NullLogger<UpdateSettingsSectionViewModel>.Instance);

            section.RequestCancelDownload();
            await section.CancelInstallAsync();

            await coordinator.CheckAsync(manual: true, CancellationToken.None);

            var firstInstall = section.InstallUpdateCommand.ExecuteAsync(null);
            await source.DownloadEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await section.CancelInstallAsync();
            await firstInstall;

            Assert.That(coordinator.Pending, Is.Null);
            Assert.That(lifetime.ShutdownCalls, Is.Zero);

            source.WaitOnDownload = false;
            await section.InstallUpdateCommand.ExecuteAsync(null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(coordinator.Pending, Is.Not.Null);
                Assert.That(coordinator.Stage, Is.EqualTo(UpdateStage.ReadyToApply));
                Assert.That(section.StatusText, Is.EqualTo(Strings.Format_Settings_Update_StatusPendingExit("9.9.0")));
                Assert.That(lifetime.ShutdownCalls, Is.EqualTo(1));
            }
        }
        finally
        {
            TryDeleteDir(tempDir);
        }
    }

    [TestCase(true, true, false, false, TestName = "Применённое обновление само перезапустило приложение – запасной запуск не нужен")]
    [TestCase(true, false, false, true, TestName = "Запрошенный перезапуск при неприменённом обновлении запускает запасной процесс")]
    [TestCase(false, false, false, false, TestName = "Обычный выход без запроса перезапуска не запускает новый процесс")]
    [TestCase(true, false, true, false, TestName = "Флаг пропуска при выходе блокирует и запасной запуск")]
    public void Запасной_перезапуск_при_выходе_срабатывает_только_после_запроса_и_при_неприменённом_обновлении(
        bool restartRequested,
        bool updateApplied,
        bool skipUpdateApply,
        bool expected)
    {
        Assert.That(App.ShouldLaunchFallbackRestart(restartRequested, updateApplied, skipUpdateApply), Is.EqualTo(expected));
    }

    [Test]
    public async Task Фоновая_проверка_стартует_сразу_после_закрытия_карточки_первого_запуска()
    {
        ISettingsStore store = new MemorySettings();
        store.SetBool(SettingsKeys.WelcomePending, true);
        var options = UpdateSetup.CreateOptions();
        var updateSettings = new SettingsStoreUpdateSettings(store, options, UpdateSetup.SettingsKeys);
        var env = new UpdateEnvironment(UpdateKind.SingleFile, false, new Version(2, 8, 93), 10, @"C:\app\SpaceSnoop.Wpf.exe", "x64");
        var source = new FakeReleaseSource(
            [
                new ReleaseInfo(
                    "v2.8.93",
                    "https://example.invalid/v2.8.93",
                    string.Empty,
                    false,
                    false,
                    [],
                    "SpaceSnoop 2.8.93",
                    DateTimeOffset.UtcNow),
            ],
            "{}");
        var coordinator = new UpdateCoordinator(
            new UpdateChecker(source, env, options.Check),
            new SingleFileSwapInstaller(new UpdateDownloader(source), env),
            updateSettings,
            env);

        using var service = new UpdateBackgroundService(
            coordinator,
            env,
            updateSettings,
            store,
            NullLogger<UpdateBackgroundService>.Instance,
            TimeProvider.System,
            TimeSpan.Zero);

        service.Start();
        await Task.Delay(50);

        Assert.That(source.CheckCalls, Is.Zero);

        store.SetBool(SettingsKeys.WelcomePending, false);
        await source.CheckEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await service.StopAsync();

        Assert.That(source.CheckCalls, Is.EqualTo(1));
    }

    private static byte[] ZipExecutable(byte[] executable)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry("SpaceSnoop-v9.9.0.exe").Open();
            entry.Write(executable);
        }

        return buffer.ToArray();
    }

    private static string CreateTempDir()
    {
        var path = Path.Combine(Path.GetTempPath(), "spacesnoop-updates-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            TestContext.Progress.WriteLine(ex.Message);
        }
    }

    private sealed class FakeReleaseSource(
        IReadOnlyList<ReleaseInfo> releases,
        string manifestJson,
        byte[]? payload = null) : IReleaseSource
    {
        private int _checkCalls;

        public bool WaitOnDownload { get; set; }

        public int CheckCalls => Volatile.Read(ref _checkCalls);

        public TaskCompletionSource CheckEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource DownloadEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _checkCalls);
            CheckEntered.TrySetResult();
            return Task.FromResult(releases.FirstOrDefault());
        }

        public Task<IReadOnlyList<ReleaseInfo>> GetReleasesAsync(int limit, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _checkCalls);
            CheckEntered.TrySetResult();
            return Task.FromResult(releases);
        }

        public Task<string?> DownloadTextAsync(string url, CancellationToken cancellationToken)
        {
            return Task.FromResult<string?>(manifestJson);
        }

        public async Task DownloadFileAsync(string url, string destinationPath, IProgress<int>? progress, CancellationToken cancellationToken)
        {
            DownloadEntered.TrySetResult();

            if (WaitOnDownload)
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
            await File.WriteAllBytesAsync(destinationPath, payload ?? [], cancellationToken);
            progress?.Report(100);
        }
    }
}
