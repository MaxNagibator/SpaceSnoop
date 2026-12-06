using KeepShell.ViewModels;
using KeepShell.Views;
using System.Globalization;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Media;

namespace SpaceSnoop.Wpf.Views.Behaviors;

/// <summary>
/// Overrides hardcoded Russian chrome strings inside KeepShell's NavigationRailView
/// with live localization bindings from LocalizationSource.
/// </summary>
public static class NavigationRailLocalization
{
    public static readonly DependencyProperty EnabledProperty = DependencyProperty.RegisterAttached(
        "Enabled",
        typeof(bool),
        typeof(NavigationRailLocalization),
        new(false, OnEnabledChanged));

    public static bool GetEnabled(DependencyObject element)
    {
        return (bool)element.GetValue(EnabledProperty);
    }

    public static void SetEnabled(DependencyObject element, bool value)
    {
        element.SetValue(EnabledProperty, value);
    }

    private static void OnEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not NavigationRailView rail)
        {
            return;
        }

        rail.Loaded -= OnRailLoaded;

        if (e.NewValue is not true)
        {
            return;
        }

        rail.Loaded += OnRailLoaded;
        if (rail.IsLoaded)
        {
            Apply(rail);
        }
    }

    private static void OnRailLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is NavigationRailView rail)
        {
            Apply(rail);
        }
    }

    internal static void Apply(NavigationRailView rail)
    {
        rail.ApplyTemplate();

        foreach (var child in Descendants(rail))
        {
            switch (child)
            {
                case Button button:
                    BindButton(button);
                    break;
                case ScrollViewer scrollViewer when !IsInsideChildButton(scrollViewer, rail):
                    BindSingle(scrollViewer, AutomationProperties.NameProperty, "Shell.Nav.ScrollName");
                    break;
                case ItemsControl itemsControl:
                    BindSingle(itemsControl, AutomationProperties.NameProperty, "Shell.Nav.SectionsName");
                    break;
            }
        }
    }

    private static void BindButton(Button button)
    {
        var commandPath = BindingOperations.GetBinding(button, ButtonBase.CommandProperty)?.Path?.Path;

        if (commandPath == nameof(ShellViewModelBase.ToggleNavCommand))
        {
            BindCollapseToggle(button);
        }
        else if (commandPath == nameof(ShellViewModelBase.OpenSettingsCommand))
        {
            BindSettingsButton(button);
        }
    }

    private static void BindCollapseToggle(Button button)
    {
        if (FindDescendant<TextBlock>(button) is { } label)
        {
            BindSingle(label, TextBlock.TextProperty, "Shell.Nav.Collapse");
        }

        BindingOperations.SetBinding(button, FrameworkElement.ToolTipProperty, CreateCollapseTipBinding());
        BindingOperations.SetBinding(button, AutomationProperties.NameProperty, CreateCollapseTipBinding());
    }

    private static void BindSettingsButton(Button button)
    {
        if (FindDescendant<TextBlock>(button) is { } label)
        {
            BindSingle(label, TextBlock.TextProperty, "Shell.Nav.Settings");
        }

        BindSingle(button, FrameworkElement.ToolTipProperty, "Shell.Nav.Settings");
        BindSingle(button, AutomationProperties.NameProperty, "Shell.Nav.Settings");
    }

    private static void BindSingle(DependencyObject target, DependencyProperty property, string key)
    {
        BindingOperations.SetBinding(
            target,
            property,
            new Binding($"[{key}]")
            {
                Source = LocalizationSource.Instance,
                Mode = BindingMode.OneWay,
            });
    }

    private static MultiBinding CreateCollapseTipBinding()
    {
        var binding = new MultiBinding { Converter = CollapseTipConverter.Instance };
        binding.Bindings.Add(new Binding(nameof(ShellViewModelBase.IsNavCollapsed)));
        binding.Bindings.Add(new Binding("[Shell.Nav.CollapseTip]") { Source = LocalizationSource.Instance, Mode = BindingMode.OneWay });
        binding.Bindings.Add(new Binding("[Shell.Nav.ExpandTip]") { Source = LocalizationSource.Instance, Mode = BindingMode.OneWay });
        return binding;
    }

    private static bool IsInsideChildButton(DependencyObject element, DependencyObject root)
    {
        for (var current = element; current is not null && !ReferenceEquals(current, root); current = ParentOf(current))
        {
            if (current is ButtonBase)
            {
                return true;
            }
        }

        return false;
    }

    private static T? FindDescendant<T>(DependencyObject root)
        where T : DependencyObject
    {
        return Descendants(root).OfType<T>().FirstOrDefault();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        var visited = new HashSet<DependencyObject>();
        var queue = new Queue<DependencyObject>();
        EnqueueChildren(root, visited, queue);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            yield return current;
            EnqueueChildren(current, visited, queue);
        }
    }

    private static void EnqueueChildren(DependencyObject parent, HashSet<DependencyObject> visited, Queue<DependencyObject> queue)
    {
        if (parent is Visual)
        {
            var visualCount = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < visualCount; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (visited.Add(child))
                {
                    queue.Enqueue(child);
                }
            }
        }

        foreach (var logicalChild in LogicalTreeHelper.GetChildren(parent))
        {
            if (logicalChild is DependencyObject dependencyChild && visited.Add(dependencyChild))
            {
                queue.Enqueue(dependencyChild);
            }
        }
    }

    private static DependencyObject? ParentOf(DependencyObject child)
    {
        return child is Visual
            ? VisualTreeHelper.GetParent(child)
            : LogicalTreeHelper.GetParent(child);
    }

    private sealed class CollapseTipConverter : IMultiValueConverter
    {
        public static CollapseTipConverter Instance { get; } = new();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
        {
            var collapsed = values.Length > 0 && values[0] is true;
            var collapseTip = values.Length > 1 ? values[1]?.ToString() ?? string.Empty : string.Empty;
            var expandTip = values.Length > 2 ? values[2]?.ToString() ?? string.Empty : string.Empty;
            return collapsed ? expandTip : collapseTip;
        }

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
