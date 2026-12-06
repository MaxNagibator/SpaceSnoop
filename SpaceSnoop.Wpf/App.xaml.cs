using KeepShell.Diagnostics;
using KeepShell.Services;
using KeepShell.Updates;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using SpaceSnoop.Wpf.Views;
using SpaceSnoop.Wpf.Views.Behaviors;
using System.Diagnostics;
using System.IO;

namespace SpaceSnoop.Wpf;

public partial class App : Application
{
    private static volatile bool _skipUpdateApply;
    private static volatile bool _restartOnExit;

    private ServiceProvider? _services;
    private KeepShellLogging? _logging;
    private ISettingsStore? _settings;

    internal static void SkipUpdateOnExit()
    {
        _skipUpdateApply = true;
    }

    internal static void RequestRestartOnExit()
    {
        _restartOnExit = true;
    }

    internal static bool ShouldLaunchFallbackRestart(bool restartRequested, bool updateApplied, bool skipUpdateApply)
    {
        return restartRequested && !updateApplied && !skipUpdateApply;
    }

    private static void ResetUpdateOnExit()
    {
        _skipUpdateApply = false;
        _restartOnExit = false;
    }

    internal static ServiceProvider ConfigureServices(ISettingsStore settings, KeepShellLogging logging)
    {
        var services = new ServiceCollection();

        services.AddSingleton(settings);
        services.AddKeepShellLogging(logging);

        services.AddSingleton<DiskSpaceCalculator>();
        services.AddSingleton<MftScanner>();
        services.AddSingleton<ScanRunner>();

        services.AddSingleton<DuplicateFinder>();
        services.AddSingleton<DockerService>();
        services.AddSingleton<ArchiveService>();
        services.AddSingleton<NetworkDriveRestore>();
        services.AddSingleton<CleanupService>();
        services.AddSingleton(provider => new NuGetCleanupService(
            Path.Combine(AppStorage.DataDirectory, AppStorage.LogsFolderName),
            provider.GetRequiredService<ILogger<NuGetCleanupService>>()));

        services.AddSingleton<ProjectCleanupService>();
        services.AddSingleton(new WorkloadCleanupService(Path.Combine(AppStorage.DataDirectory, AppStorage.LogsFolderName)));
        services.AddSingleton(new DotNetCleanService(Path.Combine(AppStorage.DataDirectory, AppStorage.LogsFolderName)));
        services.AddSingleton<CompareDirectoriesUseCase>();
        services.AddSingleton<ExecuteSyncUseCase>();

        services.AddKeepShell();
        services.AddKeepShellToasts();
        services.AddSingleton<ToastNotifier>();
        services.AddSingleton<ShellPreferences>();
        services.AddSingleton<OperationPreferences>();
        services.AddSingleton<ScanPreferences>();
        services.AddSpaceSnoopUpdates(settings);
        services.AddSingleton<ThemeSelectionViewModel>();
        services.AddSingleton(AppThemes.Packages);
        services.AddSingleton(AppThemes.Catalog);
        services.AddSingleton<ThemePackUpdateService>();
        services.AddSingleton(static provider => new ThemePacksViewModel(
            provider.GetRequiredService<ThemePackLoader>(),
            provider.GetRequiredService<ThemeSelectionViewModel>(),
            provider.GetRequiredService<IFilePicker>(),
            provider.GetRequiredService<ILogger<ThemePacksViewModel>>(),
            provider.GetRequiredService<ThemePackCatalog>(),
            provider.GetRequiredService<IThemeCatalogWindowService>(),
            provider.GetRequiredService<IDialogService>(),
            provider.GetRequiredService<IClipboardService>(),
            provider.GetRequiredService<ThemePackUpdateService>(),
            ThemeUpdateStartup.CreateRestartCallback(provider)));
        services.AddSingleton(static provider => new ThemeUpdateStartup(
            provider.GetRequiredService<ThemePackUpdateService>(),
            provider.GetRequiredService<ToastNotifier>(),
            provider.GetRequiredService<ThemePacksViewModel>(),
            ThemeUpdateStartup.CreateRestartCallback(provider),
            provider.GetRequiredService<ILogger<ThemeUpdateStartup>>()));
        services.AddSingleton<SystemTheme>();

        services.AddSingleton(
            new ErrorReportOptions
            {
                IssueRepo = () => AppInfo.RepoSlug,
                LogFileGlobs = [AppInfo.LogFileGlob],
                SessionStartMarker = AppInfo.SessionStartMarker,
            });

        services.AddSingleton<ErrorReportService>();

        services.AddKeepShellDiagnostics(
            new()
            {
                AppName = AppInfo.Name,
                AppVersion = AppInfo.Version,
                DataDirectory = AppStorage.DataDirectory,
                PortableStorage = !AppStorage.UseAppData,
                SampleInterval = TimeSpan.FromMilliseconds(AppDefaults.PerformanceSampleIntervalMs),
                WindowSamples = AppDefaults.PerformanceWindowSamples,
                HistorySamples = AppDefaults.PerformanceHistorySamples,
                HistoryPointsMax = AppDefaults.PerformanceHistoryPointsMax,
                HitchThresholdMs = AppDefaults.PerformanceHitchMs,
                HitchLogInterval = TimeSpan.FromSeconds(AppDefaults.PerformanceHitchLogIntervalSeconds),
                HitchRowsMax = AppDefaults.PerformanceHitchRowsMax,
                BundleHitchRows = AppDefaults.DiagnosticsHitchRows,
                FrameSlowMs = AppDefaults.PerformanceFrameSlowMs,
                FrameGapMs = AppDefaults.PerformanceFrameGapMs,
                ChartRefresh = TimeSpan.FromMilliseconds(AppDefaults.PerformanceChartRefreshMs),
                ChartWindow = AppDefaults.PerformanceChartWindowDefault,
                ChartHeight = AppDefaults.PerformanceChartPageHeight,
                ChartDotLimit = AppDefaults.PerformanceChartDotLimit,
                BundleLogFiles = AppDefaults.DiagnosticsLogFiles,
                BundleLogTailLines = AppDefaults.DiagnosticsLogTailLines,
                BundleNameAttempts = AppDefaults.DiagnosticsNameAttempts,
            });

        services.AddSingleton<PerformanceOperations>();
        services.AddSingleton<DiagnosticsPageViewModel>();
        services.AddSingleton<PerformanceHudViewModel>();
        services.AddSingleton<ScanOperationsCard>();
        services.AddSingleton<IDiagnosticsCard>(static provider => provider.GetRequiredService<ScanOperationsCard>());
        services.AddSingleton<IDiagnosticsBundleSource>(static provider => new SpaceSnoopBundleSource(
            provider.GetRequiredService<ISettingsStore>(),
            provider.GetRequiredService<PerformanceOperations>(),
            Path.Combine(AppStorage.DataDirectory, TomlSettingsFile.PrimaryFileName)));

        services.AddSingleton<IDiagnosticsSecretSource, SpaceSnoopSecretSource>();
        services.AddSingleton<DiagnosticsCaptureSession>();
        services.AddSingleton<DiagnosticsTrace>();

        services.AddSingleton<ScanInspectorViewModel>();
        services.AddSingleton<ScanNodeFactory>();
        services.AddSingleton<DeleteProgressDialogFactory>();
        services.AddSingleton<ArchiveProgressDialogFactory>();
        services.AddSingleton<CleanupProgressDialogFactory>();

        services.AddSingleton<DuplicateProgressDialogFactory>();

        services.AddSingleton<AppNavigator>();
        services.AddSingleton<IAppNavigator>(static provider => provider.GetRequiredService<AppNavigator>());

        services.AddSingleton<ScanViewModel>();
        services.AddSingleton<IScanAutomation>(static provider => provider.GetRequiredService<ScanViewModel>());
        services.AddSingleton(typeof(DeferredPage<>));
        services.AddSingleton<Action<SyncProfileRun>>(provider => run => provider.GetRequiredService<OverviewViewModel>().ApplyProfileRun(run));
        services.AddSingleton<SyncViewModel>();
        services.AddSingleton<ISyncAutomation>(static provider => provider.GetRequiredService<SyncViewModel>());
        services.AddSingleton<OverviewViewModel>();
        services.AddSingleton<IScheduleRunner, ScheduleRunner>();
        services.AddSingleton<ScheduleViewModel>();
        services.AddSingleton<DockerViewModel>();
        services.AddSingleton<CleanupViewModel>();
        services.AddSingleton<ICleanupAutomation>(static provider => provider.GetRequiredService<CleanupViewModel>());
        services.AddSingleton<CleanupPageViewModel>();
        services.AddSingleton<DeveloperCleanupViewModel>();
        services.AddSingleton<ProjectCleanupViewModel>();
        services.AddSingleton<WorkloadCleanupViewModel>();
        services.AddSingleton<DotNetCleanViewModel>();
        services.AddSingleton<ChatViewModel>();
        services.AddSingleton<LogsViewModel>();
        services.AddSingleton<AboutViewModel>();
        services.AddSingleton<SettingsViewModel>();

        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<MainWindow>();

        services.AddSingleton<AgentPreferences>();
        services.AddSingleton<AgentModelSelector>();
        services.AddSingleton(provider => new ChatHistoryStore(provider.GetRequiredService<ILogger<ChatHistoryStore>>()));
        services.AddSingleton(provider => new AgentTranscriptStore(
            provider.GetRequiredService<AgentPreferences>(),
            provider.GetRequiredService<ILogger<AgentTranscriptStore>>()));

        services.AddSingleton<AgentBackends>();

        services.AddSingleton<McpPreferences>();
        services.AddSingleton<McpBridge>();
        services.AddSingleton(provider => new Lazy<McpBridge>(provider.GetRequiredService<McpBridge>));
        services.AddSingleton<McpServerHost>();
        services.AddSingleton<Func<McpServerHost>>(provider => provider.GetRequiredService<McpServerHost>);
        services.AddSingleton<McpServerController>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true,
            });
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        ResetUpdateOnExit();
        var startedAt = Stopwatch.GetTimestamp();

        base.OnStartup(e);

        var syncIndex = Array.FindIndex(e.Args, static arg => string.Equals(arg, AppInfo.SyncArgument, StringComparison.OrdinalIgnoreCase));
        var galleryIndex = Array.FindIndex(e.Args, static arg => string.Equals(arg, AppInfo.GalleryArgument, StringComparison.OrdinalIgnoreCase));
        var isFinalizeUpdate = e.Args.Any(static arg => string.Equals(arg, UpdateApplier.FinalizeArgument, StringComparison.OrdinalIgnoreCase));

        GalleryFixture? galleryFixture = null;
        string logsDirectory;

        try
        {
            AppResources.InstallInto(this);
            ToolTipOwnerWatch.Install();

            if (galleryIndex >= 0)
            {
                galleryFixture = GalleryFixtures.Create();
            }

            var candidate = galleryFixture is not null
                ? Path.Combine(galleryFixture.Root, AppStorage.LogsFolderName)
                : Path.Combine(AppStorage.DataDirectory, AppStorage.LogsFolderName);

            _logging = KeepShellLogging.Bootstrap(
                new()
                {
                    LogsDirectory = candidate,
                    FileNamePrefix = AppInfo.LogFilePrefix,
                    MinimumLevelOverrides = AppDefaults.LogLevelOverrides,
                });

            logsDirectory = candidate;
        }
        catch (Exception ex) when (syncIndex < 0 && galleryIndex < 0)
        {
            ReportStartupFailure(ex, null);
            return;
        }

        if (isFinalizeUpdate)
        {
            FinalizeUpdate();
        }

        if (syncIndex >= 0)
        {
            SkipUpdateOnExit();
            var profileId = (syncIndex + 1) < e.Args.Length ? e.Args[syncIndex + 1] : null;
            RunHeadlessSync(profileId);
            return;
        }

        if (galleryIndex >= 0)
        {
            SkipUpdateOnExit();
            RunGallery(e.Args.Skip(galleryIndex + 1), galleryFixture);
            return;
        }

        AttachExceptionHandlers(logsDirectory);

        StyledMessageBox.DefaultTitle = AppInfo.Name;

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        StartupSplash? splash = null;

        try
        {
            var settingsPath = Path.Combine(AppStorage.DataDirectory, TomlSettingsFile.PrimaryFileName);
            var freshProfile = !AppStorage.HasSettings(AppStorage.DataDirectory);
            ISettingsStore settings = new SettingsStore(settingsPath);
            _settings = settings;
            LocalizationSource.Instance.Apply(settings.GetEnum(SettingsKeys.Language, AppDefaults.LanguageDefault));

            if (freshProfile)
            {
                settings.SetBool(SettingsKeys.WelcomePending, true);
                settings.SetInt(SettingsKeys.ScanTipsShown, 0);
            }

            var welcomePending = settings.GetBool(SettingsKeys.WelcomePending);
            var startupAdmin = ShellPreferences.MigrateStartupAdmin(settings);
            var elevationRefused = false;

            if (AdminStartupPrompt.Decide(AdminElevation.IsElevated, welcomePending, startupAdmin) == StartupAdminAction.Restart)
            {
                settings.Flush();

                if (AdminElevation.TryRestartAsAdmin())
                {
                    SkipUpdateOnExit();
                    Log.Information("Перезапуск с правами администратора по настройке запуска");
                    Shutdown();
                    return;
                }

                elevationRefused = true;
            }

            AppThemes.Register(typeof(App).Assembly);
            ThemeManager.Apply(AppThemes.StartupKey(settings, freshProfile));
            FontScaleManager.Initialize(settings.GetDouble(SettingsKeys.FontScale, FontScaleManager.DefaultScale));
            DirectWriteFontPin.PinSystemFonts();

            ViewLocator.InstallIntoApplication();

            Log.Information("{Marker}...", AppInfo.SessionStartMarker);

            splash = new(
                AppInfo.Name,
                AppInfo.Version,
                LocalizationSource.Instance.Format("App.SplashStarting", AppInfo.Name),
                2,
                _logging.CreateLogger<StartupSplash>());

            using (splash.StartSpan(LocalizationSource.Instance.Get("App.SplashPrepareServices")))
            {
                _services = ConfigureServices(settings, _logging);
            }

            ReportSettingsWriteFailures(settings, _services);

            using (splash.StartSpan(LocalizationSource.Instance.Get("App.SplashOpeningWindow")))
            {
                var window = _services.GetRequiredService<MainWindow>();
                MainWindow = window;
                window.Show();

                ShutdownMode = ShutdownMode.OnMainWindowClose;
            }

            var monitor = _services.GetRequiredService<PerformanceMonitor>();
            _services.GetRequiredService<DiagnosticsTrace>();
            monitor.ReportStartup(Stopwatch.GetElapsedTime(startedAt));

            var diagnostics = _services.GetRequiredService<DiagnosticsCollector>();
            diagnostics.CaptureMachine(MainWindow!);
            _logging.CreateLogger<MachineProfile>().MachineProfileCaptured(string.Join(" · ", diagnostics.Machine.Describe()));
            _logging.CreateLogger<SpaceSnoopBundleSource>().DiagnosticsSessionStarted(SpaceSnoopBundleSource.SessionId, Environment.ProcessId, AppInfo.InformationalVersion);

            var networkDrives = _services.GetRequiredService<NetworkDriveRestore>();
            var scan = _services.GetRequiredService<ScanViewModel>();
            var uiDispatcher = _services.GetRequiredService<IUiDispatcher>();
            networkDrives.Start(AdminElevation.IsElevated, _logging.CreateLogger<DriveCatalog>());
            _ = RestoreNetworkDrivesAsync(networkDrives, scan, uiDispatcher);

            _services.GetRequiredService<McpServerController>().Apply();
            _services.GetRequiredService<SystemTheme>().Watch();
            monitor.Start();

            _ = Task.Run(() => ScheduleReconciler.Reconcile(settings, _logging.CreateLogger<ScheduleViewModel>()));
            _services.GetRequiredService<ThemeUpdateStartup>().Start();
            _services.GetRequiredService<UpdateBackgroundService>().Start();

            splash.Dispose();
            splash = null;

            _ = AskAboutAdministratorAsync(_services, elevationRefused);
        }
        catch (Exception ex)
        {
            splash?.Dispose();
            ReportStartupFailure(ex, logsDirectory);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_services is not null)
        {
            StopBackgroundUpdates(_services);
        }

        _settings?.Close();

        _services?.Dispose();

        var updateApplied = !_skipUpdateApply && ApplyPendingUpdate();

        if (ShouldLaunchFallbackRestart(_restartOnExit, updateApplied, _skipUpdateApply))
        {
            LaunchFallbackRestart();
        }

        _logging?.Dispose();
        base.OnExit(e);
    }

    private void FinalizeUpdate()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrEmpty(executablePath) || _logging is null)
        {
            return;
        }

        try
        {
            UpdateFinalizer.Run(
                UpdateEnvironment.GetStagingDirectory(executablePath),
                executablePath,
                _logging.CreateLogger<App>());
        }
        catch (Exception ex)
        {
            _logging.CreateLogger<App>().UpdateFinalizeFailed(ex);
        }
    }

    private void StopBackgroundUpdates(ServiceProvider services)
    {
        try
        {
            var background = services.GetService<UpdateBackgroundService>();

            if (background is not null)
            {
                using var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                Task.Run(() => background.StopAsync(timeoutCts.Token)).GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            _logging?.CreateLogger<App>().UpdateBackgroundStopFailed(ex);
        }
    }

    private bool ApplyPendingUpdate()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrEmpty(executablePath) || _logging is null)
        {
            return false;
        }

        try
        {
            var environment = UpdateEnvironment.FromEntryAssembly();

            if (environment.Kind == UpdateKind.None)
            {
                return false;
            }

            return UpdateApplier.TryApplyPending(
                environment.StagingDirectory,
                executablePath,
                environment.CurrentVersion,
                new ProcessRelauncher(_logging.LoggerFactory.CreateLogger<ProcessRelauncher>()),
                _logging.CreateLogger<App>());
        }
        catch (Exception ex)
        {
            _logging.CreateLogger<App>().UpdateApplyFailed(ex);
            return false;
        }
    }

    private void LaunchFallbackRestart()
    {
        var executablePath = Environment.ProcessPath;

        if (string.IsNullOrEmpty(executablePath))
        {
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo(executablePath)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(executablePath) ?? string.Empty,
            };
            using var process = Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            _logging?.CreateLogger<App>().UpdateFallbackRestartFailed(ex);
        }
    }

    private void ReportStartupFailure(Exception exception, string? logsDirectory)
    {
        SkipUpdateOnExit();
        Log.Fatal(exception, $"{AppInfo.Name}.Wpf не смог запуститься");

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var text = StartupFailureNote.Describe(exception, logsDirectory);
        var caption = LocalizationSource.Instance.Format("App.StartupFailureTitle", AppInfo.Name);

        try
        {
            StyledMessageBox.Show(text, caption, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception)
        {
            MessageBox.Show(text, caption, MessageBoxButton.OK, MessageBoxImage.Error);
        }

        Shutdown(1);
    }

    private void ReportSettingsWriteFailures(ISettingsStore settings, ServiceProvider services)
    {
        var logger = _logging!.CreateLogger<App>();
        var dispatcher = services.GetRequiredService<IUiDispatcher>();
        var notifier = services.GetRequiredService<ToastNotifier>();

        settings.WriteFailed += (_, failure) =>
        {
            logger.SettingsWriteFailed(failure.Exception, failure.FilePath);

            dispatcher.Invoke(() => notifier.Notify(
                LocalizationSource.Instance.Format("App.SettingsWriteFailed", failure.FilePath),
                StatusSeverity.Error));
        };
    }

    private static async Task RestoreNetworkDrivesAsync(NetworkDriveRestore networkDrives, ScanViewModel scan, IUiDispatcher uiDispatcher)
    {
        try
        {
            await foreach (var result in networkDrives.WatchAsync())
            {
                if (result.Succeeded)
                {
                    var rootPath = $"{result.Drive.LocalName}{Path.DirectorySeparatorChar}";
                    uiDispatcher.Invoke(() => scan.Drives.RefreshVolume(rootPath));
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Сетевые диски пользователя в сеансе администратора не переподключены");
        }
    }

    private static async Task AskAboutAdministratorAsync(ServiceProvider services, bool elevationRefused)
    {
        var isElevated = AdminElevation.IsElevated;
        var scan = services.GetRequiredService<ScanViewModel>();
        var shell = services.GetRequiredService<ShellPreferences>();
        var notifier = services.GetRequiredService<ToastNotifier>();
        var welcomePending = scan.FirstRun.IsVisible;

        Log.Information(isElevated ? "Приложение запущено от имени администратора" : "Приложение запущено без прав администратора");

        if (elevationRefused)
        {
            Log.Information("Повышение прав при запуске отклонено пользователем, работа продолжается без прав администратора");
        }
        else
        {
            switch (AdminStartupPrompt.Decide(isElevated, welcomePending, shell.StartupAdmin))
            {
                case StartupAdminAction.WelcomeCard:
                    Log.Information("Первый запуск: вместо вопроса о правах администратора показана карточка первого запуска");
                    break;

                case StartupAdminAction.None when !isElevated:
                    Log.Information("Предупреждение о запуске без прав администратора отключено в настройках");
                    break;
            }
        }

        try
        {
            var prompt = new AdminStartupPrompt(services.GetRequiredService<IDialogService>(), shell, scan.RestartPrompt.RunAsync, notifier);
            await prompt.RunAsync(isElevated, welcomePending, elevationRefused);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Вопрос о правах администратора не показан");
        }
    }

    private void RunGallery(IEnumerable<string> args, GalleryFixture? preparedFixture)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        AppThemes.Register(typeof(App).Assembly);
        AppThemes.Packages.RegisterInstalled();

        var directory = Path.Combine(AppStorage.DataDirectory, GalleryRunner.FolderName);
        var options = GalleryOptions.Parse(args, directory);

        _ = Dispatcher.InvokeAsync(async () =>
        {
            var exitCode = 1;

            try
            {
                var fixture = preparedFixture ?? GalleryFixtures.Create();
                var settingsPath = Path.Combine(fixture.Root, TomlSettingsFile.PrimaryFileName);
                ISettingsStore settings = new SettingsStore(settingsPath);
                _settings = settings;
                LocalizationSource.Instance.Apply(settings.GetEnum(SettingsKeys.Language, AppDefaults.LanguageDefault));
                SyncProfileStore.Save(settings, GalleryFixtures.Profiles(fixture));
                settings.SetBool(UpdateSetup.SettingsKeys.AutomaticCheckEnabled, false);
                settings.SetDouble(SettingsKeys.FontScale, options.Arguments.FontScale);

                ThemeManager.Apply(AppThemes.LightKey);
                FontScaleManager.Initialize(settings.GetDouble(SettingsKeys.FontScale, FontScaleManager.DefaultScale));
                ViewLocator.InstallIntoApplication();

                _services = ConfigureServices(settings, _logging!);

                var logger = _logging!.CreateLogger<App>();
                var host = GalleryHost.Create(_services, fixture, options, logger);

                exitCode = await GalleryRunner.RunAsync(host, options.Arguments, new GalleryJournal(logger));
            }
            catch (Exception ex)
            {
                Log.Fatal(ex.Unwrap(), "Галерея не отрисована");
            }

            Shutdown(exitCode);
        });
    }

    private void RunHeadlessSync(string? profileId)
    {
        var exitCode = 1;

        try
        {
            var settingsPath = Path.Combine(AppStorage.DataDirectory, TomlSettingsFile.PrimaryFileName);
            ISettingsStore settings = new SettingsStore(settingsPath);
            _settings = settings;
            LocalizationSource.Instance.Apply(settings.GetEnum(SettingsKeys.Language, AppDefaults.LanguageDefault));
            exitCode = HeadlessSync.Run(settings, _logging!, profileId);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "Автосинхронизация не смогла запуститься");
        }

        Shutdown(exitCode);
    }

    private void AttachExceptionHandlers(string logsDirectory)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Fatal(args.ExceptionObject as Exception, "Необработанное исключение домена");

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error(args.Exception, "Необработанное исключение UI-потока");
            StyledMessageBox.Show(
                UnexpectedErrorNote.Describe(logsDirectory),
                LocalizationSource.Instance.Get("App.UnexpectedErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            args.Handled = true;
        };
    }
}
