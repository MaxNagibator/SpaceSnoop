using Microsoft.Extensions.DependencyInjection;
using System.Net;

namespace SpaceSnoop.Wpf.Mcp;

public sealed partial class McpServerHost : ObservableObject, IDisposable
{
    private readonly McpPreferences _preferences;
    private readonly McpBridge _bridge;
    private readonly ScanPreferences _scan;
    private readonly DiagnosticsCaptureSession _captures;
    private readonly ILogger<McpServerHost> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private McpHttpListener? _server;
    private volatile bool _disposed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning))]
    private string? _endpoint;

    [ObservableProperty]
    private string? _lastError;

    public bool IsRunning => Endpoint is not null;

    public McpServerHost(McpPreferences preferences, McpBridge bridge, ScanPreferences scan, DiagnosticsCaptureSession captures, ILogger<McpServerHost> logger)
    {
        _preferences = preferences;
        _bridge = bridge;
        _scan = scan;
        _captures = captures;
        _logger = logger;
    }

    public void Apply()
    {
        if (_disposed)
        {
            return;
        }

        _ = ApplyAsync();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        try
        {
            if (!Task.Run(StopAsync).Wait(TimeSpan.FromSeconds(AppDefaults.McpShutdownTimeoutSeconds)))
            {
                _logger.McpServerStopTimedOut(AppDefaults.McpShutdownTimeoutSeconds);
            }
        }
        catch (Exception exception)
        {
            _logger.McpServerStopFailed(exception.Unwrap());
        }
    }

    private Task ApplyAsync()
    {
        return Task.Run(ApplyCoreAsync);
    }

    private async Task ApplyCoreAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        var port = _preferences.Port;

        try
        {
            await StopCoreAsync().ConfigureAwait(false);
            if (_disposed || !_preferences.Enabled)
            {
                LastError = null;
                return;
            }

            var token = _preferences.Token.Trim();
            if (token.Length == 0)
            {
                LastError = Strings.Mcp_Server_TokenMissing;
                _logger.McpServerTokenMissing();
                return;
            }

            port = _preferences.Port;
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(_bridge);
            services.AddSingleton(_captures);
            var mcp = services.AddMcpServer().WithTools<SpaceSnoopTools>();
            if (_scan.DuplicatesEnabled)
            {
                mcp.WithTools<SpaceSnoopDuplicateTools>();
            }

            _server = new McpHttpListener(port, token, services, _logger);
            LastError = null;
            Endpoint = _server.Endpoint;
            _ = ObserveAsync(_server);
            _logger.McpServerStarted(Endpoint);
            if (AdminElevation.IsElevated)
            {
                _logger.McpServerElevated(Endpoint);
            }
        }
        catch (HttpListenerException exception)
        {
            LastError = Strings.Format_Mcp_Server_PortUnavailable(port);
            _logger.McpServerFailed(exception, port);
        }
        catch (Exception exception)
        {
            LastError = Strings.Mcp_Server_Failed;
            _logger.McpServerFailed(exception, port);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task ObserveAsync(McpHttpListener server)
    {
        try
        {
            await server.Completion.ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            await _gate.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_server == server)
                {
                    _server = null;
                    Endpoint = null;
                    LastError = Strings.Mcp_Server_Failed;
                    _logger.McpServerFailed(exception, server.Port);
                }
            }
            finally
            {
                _gate.Release();
            }
        }
    }

    private async Task StopAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            await StopCoreAsync().ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task StopCoreAsync()
    {
        if (_server is not { } server)
        {
            return;
        }

        _server = null;
        try
        {
            await server.DisposeAsync().ConfigureAwait(false);
            _logger.McpServerStopped();
        }
        finally
        {
            Endpoint = null;
        }
    }
}
