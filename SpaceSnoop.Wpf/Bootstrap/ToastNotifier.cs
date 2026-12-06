using System.Collections.Specialized;

namespace SpaceSnoop.Wpf.Bootstrap;

public sealed class ToastNotifier
{
    private static string UndoCaption => LocalizationSource.Instance.Get("Toast.Undo");

    private readonly ToastHostViewModel _toasts;
    private readonly ShellPreferences _prefs;
    private Action? _lastUndo;
    private Action? _lastDiscard;
    private ToastViewModel? _lastUndoToast;

    public ToastNotifier(ToastHostViewModel toasts, ShellPreferences prefs)
    {
        _toasts = toasts;
        _prefs = prefs;
        _toasts.Toasts.CollectionChanged += OnToastsChanged;
    }

    public void ClearUndo()
    {
        ClearUndo(discard: true);
    }

    public void Notify(string message, StatusSeverity severity = StatusSeverity.Info, Action? onUndo = null, Action? onDiscard = null)
    {
        if (onUndo is not null)
        {
            var previousToast = _lastUndoToast;
            ClearUndo(discard: true);

            if (previousToast is not null)
            {
                _toasts.DismissCommand.Execute(previousToast);
            }
        }
        else if (!_prefs.EnableToastNotifications)
        {
            ClearUndo(discard: true);
            return;
        }
        else
        {
            _lastUndo = null;
        }

        if (!_prefs.EnableToastNotifications)
        {
            onDiscard?.Invoke();
            return;
        }

        if (onUndo is null)
        {
            _toasts.Show(message, severity);
            return;
        }

        _lastUndo = onUndo;
        _lastDiscard = onDiscard;
        _lastUndoToast = null;

        ToastViewModel? toast = null;
        var undone = false;
        var undo = new RelayCommand(() =>
        {
            if (undone || !ReferenceEquals(_lastUndo, onUndo))
            {
                return;
            }

            undone = true;
            ClearUndo(discard: false);
            onUndo();
            _toasts.DismissCommand.Execute(toast);
        });

        toast = _toasts.Show(message, severity, null, UndoCaption, undo);
        _lastUndoToast = toast;
    }

    public void Notify(
        string message,
        string actionText,
        Action action,
        StatusSeverity severity = StatusSeverity.Info,
        TimeSpan? duration = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(actionText);
        ArgumentNullException.ThrowIfNull(action);

        if (!_prefs.EnableToastNotifications)
        {
            return;
        }

        _toasts.Show(message, actionText, action, severity, duration);
    }

    private void OnToastsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (_lastUndoToast is not null && !_toasts.Toasts.Contains(_lastUndoToast))
        {
            ClearUndo(discard: true);
        }
    }

    private void ClearUndo(bool discard)
    {
        var onDiscard = discard ? _lastDiscard : null;
        _lastUndo = null;
        _lastDiscard = null;
        _lastUndoToast = null;
        onDiscard?.Invoke();
    }
}
