using Microsoft.Extensions.DependencyInjection;
using System.IO;
using System.Net;

namespace SpaceSnoop.Wpf.Mcp;

internal sealed class McpHttpListener : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly TaskCompletionSource _shutdown = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ILogger _logger;

    internal int Port { get; }

    internal string Endpoint { get; }

    internal Task Completion { get; }

    internal McpHttpListener(int port, string token, IServiceCollection services, ILogger logger)
    {
        Port = port;
        _logger = logger;
        var address = $"http://127.0.0.1:{port}";
        Endpoint = address + AppDefaults.McpEndpointPath;

        try
        {
            _listener.Prefixes.Add($"{address}/");
            _listener.Start();
            Completion = ListenAsync(services.BuildServiceProvider(), token);
        }
        catch
        {
            _listener.Close();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.TrySetResult();
        await Completion.ConfigureAwait(false);
    }

    private async Task ListenAsync(ServiceProvider services, string token)
    {
        await using var provider = services;
        using var stopping = new CancellationTokenSource();
        var requests = new HashSet<Task>();
        Task<HttpListenerContext>? pending = null;
        try
        {
            while (!_shutdown.Task.IsCompleted)
            {
                pending = _listener.GetContextAsync();
                if (await Task.WhenAny(_shutdown.Task, pending).ConfigureAwait(false) == _shutdown.Task)
                {
                    break;
                }

                var context = await pending.ConfigureAwait(false);
                pending = null;
                requests.RemoveWhere(static task => task.IsCompletedSuccessfully);
                requests.Add(ServeAsync(context, provider, token, stopping.Token));
            }
        }
        finally
        {
            try
            {
                await stopping.CancelAsync().ConfigureAwait(false);
                await Task.WhenAll(requests).ConfigureAwait(false);
            }
            finally
            {
                _listener.Close();
                if (pending is not null)
                {
                    await ((Task)pending).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                }
            }
        }
    }

    private async Task ServeAsync(HttpListenerContext context, IServiceProvider services, string token, CancellationToken cancellationToken)
    {
        await Task.Yield();

        var response = context.Response;
        try
        {
            await using var registration = cancellationToken.Register(response.Abort);
            cancellationToken.ThrowIfCancellationRequested();
            await McpHttpRequest.HandleAsync(context, services, Port, token, cancellationToken).ConfigureAwait(false);
            response.Close();
        }
        catch (Exception exception) when (cancellationToken.IsCancellationRequested || exception is HttpListenerException or IOException)
        {
            response.Abort();
        }
        catch (Exception exception)
        {
            _logger.McpRequestFailed(exception.GetType().Name);
            response.Abort();
        }
    }
}
