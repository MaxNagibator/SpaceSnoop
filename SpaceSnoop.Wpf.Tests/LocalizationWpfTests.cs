using KeepShell.Bootstrap;
using KeepShell.Diagnostics;
using KeepShell.Services;
using KeepShell.Testing;
using KeepShell.ViewModels;
using KeepShell.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Serilog.Events;
using SpaceSnoop.Core;
using SpaceSnoop.Core.Localization;
using SpaceSnoop.Wpf.Agent;
using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Bootstrap.Storage;
using SpaceSnoop.Wpf.Diagnostics;
using SpaceSnoop.Wpf.Localization;
using SpaceSnoop.Wpf.Mcp;
using SpaceSnoop.Wpf.ViewModels;
using SpaceSnoop.Wpf.ViewModels.Settings;
using SpaceSnoop.Wpf.Views;
using SpaceSnoop.Wpf.Views.Behaviors;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class LocalizationWpfTests
{
    private AppLanguage _originalSetting;
    private string _originalCode = null!;

    [SetUp]
    public void SetUp()
    {
        _originalSetting = LocalizationSource.Instance.CurrentSetting;
        _originalCode = LocalizationSource.Instance.CurrentCode;
    }

    [TearDown]
    public void TearDown()
    {
        if (_originalSetting == AppLanguage.System)
        {
            LocalizationSource.Instance.Apply(AppLanguage.System);
        }
        else
        {
            LocalizationSource.Instance.Apply(_originalCode == LanguageResolver.RussianCode ? AppLanguage.Russian : AppLanguage.English);
        }
    }

    [Test]
    public void WpfStrings_have_matching_keys_and_non_empty_values()
    {
        var englishKeys = LocalizationSource.KeysFor(LanguageResolver.EnglishCode);
        var russianKeys = LocalizationSource.KeysFor(LanguageResolver.RussianCode);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(englishKeys, Is.Not.Empty);
            Assert.That(russianKeys, Is.EquivalentTo(englishKeys));
        }

        LocalizationSource.Instance.Apply(AppLanguage.English);
        foreach (var key in englishKeys)
        {
            Assert.That(LocalizationSource.Instance.Get(key), Is.Not.Null.And.Not.Empty, $"Empty EN translation for {key}");
        }

        LocalizationSource.Instance.Apply(AppLanguage.Russian);
        foreach (var key in russianKeys)
        {
            Assert.That(LocalizationSource.Instance.Get(key), Is.Not.Null.And.Not.Empty, $"Empty RU translation for {key}");
        }
    }

    [Test]
    public void TrExtension_updates_wpf_element_text_at_runtime_when_language_changes()
    {
        _ = TestApplication.Ensure(AppResources.Sources);

        const string xaml = """
            <TextBlock xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:loc="clr-namespace:SpaceSnoop.Wpf.Localization;assembly=SpaceSnoop.Wpf"
                       Text="{loc:Tr Settings.Appearance.Language.Label}" />
            """;

        var block = (TextBlock)XamlReader.Parse(xaml);

        LocalizationSource.Instance.Apply(AppLanguage.Russian);
        Assert.That(block.Text, Is.EqualTo("Язык интерфейса"));

        LocalizationSource.Instance.Apply(AppLanguage.English);
        Assert.That(block.Text, Is.EqualTo("Language"));
    }

    [Test]
    public void ShellPreferences_language_persists_and_updates_enum_options_at_runtime()
    {
        ISettingsStore store = new MemorySettings();
        var preferences = new ShellPreferences(store);
        var systemOption = SettingsOptions.Languages.First(static x => x.Value == AppLanguage.System);

        Assert.That(preferences.Language, Is.EqualTo(AppLanguage.System));

        preferences.Language = AppLanguage.Russian;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(store.GetEnum(SettingsKeys.Language, AppLanguage.System), Is.EqualTo(AppLanguage.Russian));
            Assert.That(LocalizationSource.Instance.CurrentCode, Is.EqualTo(LanguageResolver.RussianCode));
            Assert.That(systemOption.Label, Is.EqualTo("Как в системе"));
        }

        preferences.Language = AppLanguage.English;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(store.GetEnum(SettingsKeys.Language, AppLanguage.System), Is.EqualTo(AppLanguage.English));
            Assert.That(LocalizationSource.Instance.CurrentCode, Is.EqualTo(LanguageResolver.EnglishCode));
            Assert.That(systemOption.Label, Is.EqualTo("System default"));
        }
    }

    [Test]
    public void Runtime_language_switch_updates_agent_mcp_and_formatted_wpf_bindings()
    {
        _ = TestApplication.Ensure(AppResources.Sources);

        const string xaml = """
            <TextBlock xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                       xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                       xmlns:loc="clr-namespace:SpaceSnoop.Wpf.Localization;assembly=SpaceSnoop.Wpf"
                       DataContext="42">
                <TextBlock.Text>
                    <MultiBinding Converter="{x:Static loc:LocFormatConverter.Instance}">
                        <Binding Path="[Ui.Docker.Buckets.CountFormat]"
                                 Source="{x:Static loc:LocalizationSource.Instance}" />
                        <Binding Path="." />
                    </MultiBinding>
                </TextBlock.Text>
            </TextBlock>
            """;

        var block = (TextBlock)XamlReader.Parse(xaml);

        LocalizationSource.Instance.Apply(AppLanguage.English);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(block.Text, Is.EqualTo("Objects: 42"));
            Assert.That(AgentPersona.Name, Is.EqualTo("Shnyr"));
            Assert.That(AgentPrompt.Describe("sync_current"), Is.EqualTo("syncing"));
            Assert.That(AgentPrompt.Build(false, false), Does.Contain("Write only in English"));
            Assert.That(McpFormat.DescribePage(SectionKey.Scan), Is.EqualTo("Scan"));
            Assert.That(McpConnectSnippets.For(4, "http://127.0.0.1:7/mcp", "tok"), Does.Contain("Transport: Streamable HTTP"));
        }

        LocalizationSource.Instance.Apply(AppLanguage.Russian);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(block.Text, Is.EqualTo("Объектов: 42"));
            Assert.That(AgentPersona.Name, Is.EqualTo("Шнырь"));
            Assert.That(AgentPrompt.Describe("sync_current"), Is.EqualTo("синхронизация"));
            Assert.That(AgentPrompt.Build(false, false), Does.Contain("Пиши только по-русски"));
            Assert.That(McpFormat.DescribePage(SectionKey.Scan), Is.EqualTo("Сканирование"));
            Assert.That(McpConnectSnippets.For(4, "http://127.0.0.1:7/mcp", "tok"), Does.Contain("Транспорт: Streamable HTTP"));
        }
    }

    [Test]
    public void NavigationRailLocalization_translates_collapse_and_settings_buttons_at_runtime()
    {
        _ = TestApplication.Ensure(AppResources.Sources);

        var shell = new FakeNavShell { IsNavCollapsed = false };
        var rail = new NavigationRailView { DataContext = shell };
        NavigationRailLocalization.Apply(rail);

        var toggleButton = FindButtonByCommandPath(rail, nameof(ShellViewModelBase.ToggleNavCommand));
        var settingsButton = FindButtonByCommandPath(rail, nameof(ShellViewModelBase.OpenSettingsCommand));
        Assert.That(toggleButton, Is.Not.Null);
        Assert.That(settingsButton, Is.Not.Null);

        var collapseText = FindVisualChild<TextBlock>(toggleButton!)!;
        var settingsText = FindVisualChild<TextBlock>(settingsButton!)!;

        LocalizationSource.Instance.Apply(AppLanguage.English);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(collapseText.Text, Is.EqualTo("Collapse"));
            Assert.That(toggleButton.ToolTip, Is.EqualTo("Collapse navigation"));
            Assert.That(AutomationProperties.GetName(toggleButton), Is.EqualTo("Collapse navigation"));
            Assert.That(settingsText.Text, Is.EqualTo("Settings"));
            Assert.That(settingsButton.ToolTip, Is.EqualTo("Settings"));
            Assert.That(AutomationProperties.GetName(settingsButton), Is.EqualTo("Settings"));
        }

        shell.IsNavCollapsed = true;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(toggleButton.ToolTip, Is.EqualTo("Expand navigation"));
            Assert.That(AutomationProperties.GetName(toggleButton), Is.EqualTo("Expand navigation"));
        }

        LocalizationSource.Instance.Apply(AppLanguage.Russian);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(collapseText.Text, Is.EqualTo("Свернуть"));
            Assert.That(toggleButton.ToolTip, Is.EqualTo("Развернуть навигацию"));
            Assert.That(AutomationProperties.GetName(toggleButton), Is.EqualTo("Развернуть навигацию"));
            Assert.That(settingsText.Text, Is.EqualTo("Настройки"));
            Assert.That(settingsButton.ToolTip, Is.EqualTo("Настройки"));
        }
    }

    [Test]
    public void DiagnosticsPage_switches_metrics_chart_and_view_labels_at_runtime()
    {
        _ = TestApplication.Ensure(AppResources.Sources);

        using var monitor = TestDiagnostics.Monitor();
        var data = PerformanceChartData.Empty;
        var snapshot = monitor.Snapshot;

        LocalizationSource.Instance.Apply(AppLanguage.English);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(LocalizationSource.Instance.Get("Diag.Page.Title"), Is.EqualTo("Diagnostics"));
            Assert.That(DiagnosticsText.Delay(snapshot), Is.EqualTo("no samples"));
            Assert.That(DiagnosticsText.MemoryHint(snapshot), Does.Contain("managed"));
            Assert.That(DiagnosticsText.Frame(snapshot), Is.EqualTo("no frames yet"));
            Assert.That(DiagnosticsText.ChartVerdict(data), Is.EqualTo("No samples yet: collection just started or reset"));
            Assert.That(DiagnosticsText.ChartWindow(data, PerformanceChartWindow.Seconds60), Is.EqualTo("1 min"));
        }

        var view = new DiagnosticsPageView();
        var blocks = EnumerateVisuals(view).OfType<TextBlock>().ToList();
        Assert.That(blocks.Select(static b => b.Text), Does.Contain("UI responsiveness, peak"));
        Assert.That(blocks.Select(static b => b.Text), Does.Contain("Save bundle"));

        LocalizationSource.Instance.Apply(AppLanguage.Russian);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(LocalizationSource.Instance.Get("Diag.Page.Title"), Is.EqualTo("Диагностика"));
            Assert.That(DiagnosticsText.Delay(snapshot), Is.EqualTo("нет замеров"));
            Assert.That(DiagnosticsText.Frame(snapshot), Is.EqualTo("кадров ещё нет"));
            Assert.That(DiagnosticsText.ChartWindow(data, PerformanceChartWindow.Seconds60), Is.EqualTo("1 мин"));
            Assert.That(blocks.Select(static b => b.Text), Does.Contain("Отклик интерфейса, пик"));
            Assert.That(blocks.Select(static b => b.Text), Does.Contain("Сохранить пакет"));
        }
    }

    [Test]
    public void LogsPage_switches_controls_levels_and_context_menu_at_runtime()
    {
        _ = TestApplication.Ensure(AppResources.Sources);
        AppThemes.Register(typeof(App).Assembly);
        LocalizationSource.Instance.Apply(AppLanguage.English);

        var tempDir = Directory.CreateTempSubdirectory("spacesnoop-logs-loc-");
        try
        {
            var settings = new MemorySettings();
            settings.SetValue(SettingsKeys.UpdateCheckOnStartup, "false");
            using var logging = KeepShellLogging.Bootstrap(new() { LogsDirectory = tempDir.FullName, FileNamePrefix = AppInfo.LogFilePrefix });
            using var services = App.ConfigureServices(settings, logging);
            var vm = services.GetRequiredService<LogsPageViewModel>();

            Assert.That(vm.PageTitle, Is.EqualTo("Logs"));
            Assert.That(vm.PauseCaption, Is.EqualTo("Pause"));
            Assert.That(LogLevelCaptionConverter.Format(LogEventLevel.Information), Is.EqualTo("Information"));

            var view = new LogsPageView { DataContext = vm };
            view.Measure(new Size(1000, 700));
            view.Arrange(new Rect(0, 0, 1000, 700));
            view.UpdateLayout();

            var blocks = EnumerateVisuals(view).OfType<TextBlock>().ToList();
            var listBox = FindVisualChild<ListBox>(view)!;
            var menuHeaders = listBox.ContextMenu.Items.OfType<MenuItem>().Select(static m => m.Header as string).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Level"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Pause"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Auto-scroll"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Wrap lines"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Logs folder"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Report issue"));
                Assert.That(menuHeaders, Is.EqualTo(new[] { "Copy", "Select all" }));
            }

            vm.IsPaused = true;
            Assert.That(vm.PauseCaption, Is.EqualTo("Resume"));

            LocalizationSource.Instance.Apply(AppLanguage.Russian);
            menuHeaders = listBox.ContextMenu.Items.OfType<MenuItem>().Select(static m => m.Header as string).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(vm.PageTitle, Is.EqualTo("Логи"));
                Assert.That(vm.PauseCaption, Is.EqualTo("Возобновить"));
                Assert.That(LogLevelCaptionConverter.Format(LogEventLevel.Information), Is.EqualTo("Информация"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Уровень"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Возобновить"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Автопрокрутка"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Перенос строк"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Папка логов"));
                Assert.That(blocks.Select(static b => b.Text), Does.Contain("Обратиться в поддержку"));
                Assert.That(menuHeaders, Is.EqualTo(new[] { "Копировать", "Выделить всё" }));
            }
        }
        finally
        {
            tempDir.Delete(true);
        }
    }

    [Test]
    public void Bilingual_logs_switch_at_emit_and_inside_logs_page_at_runtime()
    {
        _ = TestApplication.Ensure(AppResources.Sources);
        AppThemes.Register(typeof(App).Assembly);

        var tempDir = Directory.CreateTempSubdirectory("spacesnoop-bilingual-logs-");
        try
        {
            LocalizationSource.Instance.Apply(AppLanguage.Russian);

            var settings = new MemorySettings();
            settings.SetValue(SettingsKeys.UpdateCheckOnStartup, "false");
            using var logging = KeepShellLogging.Bootstrap(new()
            {
                LogsDirectory = tempDir.FullName,
                FileNamePrefix = AppInfo.LogFilePrefix,
            });
            using var services = App.ConfigureServices(settings, logging);

            var diagnostics = services.GetRequiredService<DiagnosticsCollector>();
            diagnostics.CaptureMachine(new Border());

            var appLogger = logging.CreateLogger<App>();
            var coreLogger = logging.LoggerFactory.CreateLogger("SpaceSnoop.Core.ScanRunner");
            var splashLogger = new LocalizedSplashLogger(logging.CreateLogger<StartupSplash>());

            appLogger.AppSessionStarting(AppInfo.SessionStartMarker);
            appLogger.AppStartedElevated();
            logging.CreateLogger<MachineProfile>().MachineProfileCaptured(DiagnosticsText.MachineProfileLog(diagnostics.Machine));
            appLogger.DiagnosticsSessionStarted("sess-1", 1234, "2.8.94");
            coreLogger.ScanCompleted("C:\\", "10 GB", 5, 2, 120);
            splashLogger.LogInformation("Splash транзакция: {Name} – {Elapsed:0} мс", "Запуск SpaceSnoop", 846.0);

            var logsVm = services.GetRequiredService<LogsPageViewModel>();
            var messagesRu = logsVm.Items.Select(static r => r.Message).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(AppInfo.SessionStartMarker, Is.EqualTo("[SpaceSnoop.Wpf]"));
                Assert.That(messagesRu, Does.Contain("[SpaceSnoop.Wpf] запускается..."));
                Assert.That(messagesRu, Does.Contain("Приложение запущено от имени администратора"));
                Assert.That(messagesRu, Has.Some.Contains("Сеанс диагностики \"sess-1\": процесс 1234"));
                Assert.That(messagesRu, Has.Some.Contains("Сканирование завершено: \"C:\\\" – \"10 GB\""));
                Assert.That(messagesRu, Has.Some.Contains("Машина:"));
                Assert.That(messagesRu, Has.Some.Contains("Версия:"));
                Assert.That(messagesRu, Has.Some.Contains("Splash транзакция: \"Запуск SpaceSnoop\" – 846 мс"));
            }

            LocalizationSource.Instance.Apply(AppLanguage.English);
            appLogger.ScanCancelled("D:\\");

            var frame = new System.Windows.Threading.DispatcherFrame();
            _ = Task.Delay(220).ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
            System.Windows.Threading.Dispatcher.PushFrame(frame);

            var messagesEn = logsVm.Items.Select(static r => r.Message).ToList();
            using (Assert.EnterMultipleScope())
            {
                Assert.That(messagesEn, Does.Contain("[SpaceSnoop.Wpf] starting..."));
                Assert.That(messagesEn, Does.Contain("Application started with administrator privileges"));
                Assert.That(messagesEn, Has.Some.Contains("Diagnostics session \"sess-1\": process 1234"));
                Assert.That(messagesEn, Has.Some.Contains("Scan completed: \"C:\\\" — \"10 GB\""));
                Assert.That(messagesEn, Has.Some.Contains("Machine:"));
                Assert.That(messagesEn, Has.Some.Contains("Version:"));
                Assert.That(messagesEn, Has.Some.Contains("Splash transaction: \"Starting SpaceSnoop\" — 846 ms"));
                Assert.That(messagesEn, Does.Contain("Scan cancelled: \"D:\\\""));
            }
        }
        finally
        {
            tempDir.Delete(true);
        }
    }

    private static Button? FindButtonByCommandPath(DependencyObject root, string path)
    {
        return EnumerateVisuals(root)
            .OfType<Button>()
            .FirstOrDefault(btn => BindingOperations.GetBinding(btn, ButtonBase.CommandProperty)?.Path?.Path == path);
    }

    private static T? FindVisualChild<T>(DependencyObject root)
        where T : DependencyObject
    {
        return EnumerateVisuals(root).OfType<T>().FirstOrDefault();
    }

    private static IEnumerable<DependencyObject> EnumerateVisuals(DependencyObject root)
    {
        var visited = new HashSet<DependencyObject>();
        var queue = new Queue<DependencyObject>();

        void Enqueue(DependencyObject node)
        {
            if (node is Visual)
            {
                var count = VisualTreeHelper.GetChildrenCount(node);
                for (var i = 0; i < count; i++)
                {
                    var child = VisualTreeHelper.GetChild(node, i);
                    if (visited.Add(child))
                    {
                        queue.Enqueue(child);
                    }
                }
            }

            foreach (var logicalChild in LogicalTreeHelper.GetChildren(node))
            {
                if (logicalChild is DependencyObject dep && visited.Add(dep))
                {
                    queue.Enqueue(dep);
                }
            }
        }

        Enqueue(root);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            yield return current;
            Enqueue(current);
        }
    }

    private sealed class FakeNavShell : INotifyPropertyChanged
    {
        private bool _isNavCollapsed;

        public bool IsNavCollapsed
        {
            get => _isNavCollapsed;
            set
            {
                if (_isNavCollapsed == value)
                {
                    return;
                }

                _isNavCollapsed = value;
                PropertyChanged?.Invoke(this, new(nameof(IsNavCollapsed)));
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
