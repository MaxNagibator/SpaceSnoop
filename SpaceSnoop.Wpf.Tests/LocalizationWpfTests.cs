using KeepShell.Bootstrap;
using KeepShell.Diagnostics;
using KeepShell.Services;
using KeepShell.Testing;
using KeepShell.ViewModels;
using KeepShell.Views;
using Microsoft.Extensions.Logging.Abstractions;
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
