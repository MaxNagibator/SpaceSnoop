using KeepShell.Updates;

namespace SpaceSnoop.Wpf.Bootstrap;

public sealed class UpdateBackgroundService : IDisposable
{
    internal static readonly TimeSpan DefaultInitialDelay = TimeSpan.FromSeconds(15);

    private readonly IUpdateCoordinator _coordinator;
    private readonly IUpdateEnvironment _environment;
    private readonly IUpdateSettings _settings;
    private readonly ISettingsStore _store;
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _initialDelay;
    private readonly ILogger<UpdateBackgroundService> _logger;

    private CancellationTokenSource? _cts;
    private Task? _loop;
    private int _started;
    private bool _disposed;

    public UpdateBackgroundService(
        IUpdateCoordinator coordinator,
        IUpdateEnvironment environment,
        IUpdateSettings settings,
        ISettingsStore store,
        ILogger<UpdateBackgroundService> logger)
        : this(coordinator, environment, settings, store, logger, TimeProvider.System, DefaultInitialDelay)
    {
    }

    internal UpdateBackgroundService(
        IUpdateCoordinator coordinator,
        IUpdateEnvironment environment,
        IUpdateSettings settings,
        ISettingsStore store,
        ILogger<UpdateBackgroundService> logger,
        TimeProvider timeProvider,
        TimeSpan? initialDelay = null)
    {
        ArgumentNullException.ThrowIfNull(coordinator);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(timeProvider);

        _coordinator = coordinator;
        _environment = environment;
        _settings = settings;
        _store = store;
        _logger = logger;
        _timeProvider = timeProvider;
        _initialDelay = initialDelay ?? DefaultInitialDelay;
    }

    public void Start()
    {
        if (_disposed || Interlocked.Exchange(ref _started, 1) != 0)
        {
            return;
        }

        if (_environment.Kind == UpdateKind.None)
        {
            _logger.LogInformation("Сборка не поддерживает автообновление – фоновая проверка отключена");
            return;
        }

        _coordinator.RestorePending();

        _cts = new();
        _loop = RunLoopAsync(_cts.Token);
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_cts is not null)
        {
            try
            {
                await _cts.CancelAsync().ConfigureAwait(false);
            }
            catch (ObjectDisposedException exception)
            {
                _logger.LogDebug(exception, "Токен фоновой проверки обновлений уже освобождён");
            }

            if (_loop is not null)
            {
                try
                {
                    await _loop.WaitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException exception)
                {
                    _logger.LogDebug(exception, "Цикл фоновой проверки обновлений остановлен");
                }
            }

            _cts.Dispose();
            _cts = null;
            _loop = null;
        }

        await _coordinator.CancelPendingDownloadsAsync(cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }

    internal Task RunIterationAsync(CancellationToken cancellationToken)
    {
        if (_store.GetBool(Storage.SettingsKeys.WelcomePending))
        {
            _logger.LogDebug("Проверка обновлений пропущена: открыта карточка первого запуска");
            return Task.CompletedTask;
        }

        if (!_settings.AutomaticCheckEnabled)
        {
            _logger.LogDebug("Проверка обновлений пропущена: автопроверка выключена в настройках");
            return Task.CompletedTask;
        }

        if (!_coordinator.IsUpdatable)
        {
            _logger.LogDebug("Проверка обновлений пропущена: сборка {Kind} сейчас не обновляется", _environment.Kind);
            return Task.CompletedTask;
        }

        return _coordinator.CheckAsync(manual: false, cancellationToken);
    }

    private async Task RunLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (_initialDelay > TimeSpan.Zero)
            {
                await Task.Delay(_initialDelay, _timeProvider, cancellationToken).ConfigureAwait(false);
            }

            while (!cancellationToken.IsCancellationRequested)
            {
                if (_store.GetBool(Storage.SettingsKeys.WelcomePending))
                {
                    await WaitForWelcomeDismissedAsync(cancellationToken).ConfigureAwait(false);
                }

                await RunIterationAsync(cancellationToken).ConfigureAwait(false);

                var interval = UpdateSchedule.ClampInterval(_settings.CheckInterval, UpdateOptions.DefaultCheckInterval);
                await Task.Delay(interval, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException exception)
        {
            _logger.LogDebug(exception, "Фоновая проверка обновлений остановлена по отмене");
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Фоновая проверка обновлений остановлена из-за ошибки");
        }
    }

    private async Task WaitForWelcomeDismissedAsync(CancellationToken cancellationToken)
    {
        if (!_store.GetBool(Storage.SettingsKeys.WelcomePending))
        {
            return;
        }

        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        void OnChanged(object? sender, string key)
        {
            if (string.Equals(key, Storage.SettingsKeys.WelcomePending, StringComparison.Ordinal)
                && !_store.GetBool(Storage.SettingsKeys.WelcomePending))
            {
                ready.TrySetResult();
            }
        }

        _store.Changed += OnChanged;

        try
        {
            if (!_store.GetBool(Storage.SettingsKeys.WelcomePending))
            {
                return;
            }

            using var registration = cancellationToken.Register(
                static (state, token) => ((TaskCompletionSource)state!).TrySetCanceled(token),
                ready);

            await ready.Task.ConfigureAwait(false);
        }
        finally
        {
            _store.Changed -= OnChanged;
        }
    }
}
