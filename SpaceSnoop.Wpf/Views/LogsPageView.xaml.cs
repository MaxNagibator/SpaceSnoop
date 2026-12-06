using KeepShell.ViewModels;
using KeepShell.Views.Behaviors;
using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SpaceSnoop.Wpf.Views;

public partial class LogsPageView : UserControl
{
    private LogsPageViewModel? _vm;

    private Window? _window;

    private bool _stickToBottom = true;

    private bool _scrollScheduled;

    private bool IsOnScreen => IsVisible && (_window is null || _window.WindowState != WindowState.Minimized);

    public LogsPageView()
    {
        InitializeComponent();
        ListBoxClipboardBehavior.SetRowFormatter(LogList, FormatLogRow);
        DataContextChanged += OnDataContextChanged;
        IsVisibleChanged += OnIsVisibleChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private static string? FormatLogRow(object item)
    {
        return item is LogRowViewModel row
            ? $"{row.TimestampText} {row.LevelText} {row.FullText}"
            : null;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        Detach();
        Attach();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        Attach();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        Detach();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _vm?.SetPageActive(IsOnScreen);
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        _vm?.SetPageActive(IsOnScreen);
    }

    private void Attach()
    {
        if (_vm is not null || DataContext is not LogsPageViewModel vm)
        {
            return;
        }

        _vm = vm;
        ((INotifyCollectionChanged)vm.Items).CollectionChanged += OnItemsChanged;
        _window = Window.GetWindow(this);
        if (_window is not null)
        {
            _window.StateChanged += OnWindowStateChanged;
        }

        vm.SetPageActive(IsOnScreen);
    }

    private void Detach()
    {
        if (_vm is null)
        {
            return;
        }

        ((INotifyCollectionChanged)_vm.Items).CollectionChanged -= OnItemsChanged;
        if (_window is not null)
        {
            _window.StateChanged -= OnWindowStateChanged;
            _window = null;
        }

        _vm.SetPageActive(false);
        _vm = null;
    }

    private void OnItemsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_vm is not null && _vm.AutoScroll && _stickToBottom && e.Action == NotifyCollectionChangedAction.Add)
        {
            ScheduleScrollToEnd();
        }
    }

    private void ScheduleScrollToEnd()
    {
        if (_scrollScheduled)
        {
            return;
        }

        _scrollScheduled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(RunDeferredScroll));
    }

    private void RunDeferredScroll()
    {
        _scrollScheduled = false;
        if (_vm is not null && _vm.AutoScroll && _stickToBottom)
        {
            ScrollToEnd();
        }
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is ScrollViewer scrollViewer && Math.Abs(e.VerticalChange) >= 0.01)
        {
            _stickToBottom = scrollViewer.ScrollableHeight - scrollViewer.VerticalOffset < 4.0;
        }
    }

    private void OnJumpToBottomClick(object sender, RoutedEventArgs e)
    {
        _stickToBottom = true;
        ScrollToEnd();
    }

    private void ScrollToEnd()
    {
        if (LogList.Items.Count > 0)
        {
            LogList.ScrollIntoView(LogList.Items[^1]);
        }
    }
}
