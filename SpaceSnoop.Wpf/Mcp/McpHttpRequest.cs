using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SpaceSnoop.Wpf.Mcp;

internal static class McpHttpRequest
{
    private const string Json = "application/json";
    private const string Events = "text/event-stream";

    internal static async Task HandleAsync(
        HttpListenerContext context, IServiceProvider services, int port, string token, CancellationToken cancellationToken)
    {
        var request = context.Request;
        var response = context.Response;
        var headers = request.Headers;
        response.Headers["Cache-Control"] = "no-cache, no-store";
        if (!IPAddress.Loopback.Equals(request.LocalEndPoint.Address)
            || !IPAddress.IsLoopback(request.RemoteEndPoint.Address)
            || headers["Host"] != $"127.0.0.1:{port}"
            || !McpAuth.IsOriginAllowed(headers["Origin"]))
        {
            await RejectAsync(response, HttpStatusCode.Forbidden, "SpaceSnoop MCP: cross-origin request rejected", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!McpAuth.IsAuthorized(headers["Authorization"], headers[McpAuth.TokenHeader], token))
        {
            await RejectAsync(response, HttpStatusCode.Unauthorized, "SpaceSnoop MCP: access token required", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (request.Url?.AbsolutePath != AppDefaults.McpEndpointPath)
        {
            response.StatusCode = (int)HttpStatusCode.NotFound;
            return;
        }

        if (request.HttpMethod != "POST")
        {
            response.StatusCode = (int)HttpStatusCode.MethodNotAllowed;
            response.Headers["Allow"] = "POST";
            return;
        }

        if (!Accepts(request, Json) || !Accepts(request, Events))
        {
            await ErrorAsync(response, HttpStatusCode.NotAcceptable, "Accept both application/json and text/event-stream.", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (!MediaTypeHeaderValue.TryParse(request.ContentType, out var type)
            || !string.Equals(type.MediaType, Json, StringComparison.OrdinalIgnoreCase)
            || (type.CharSet is { } charset && !charset.Trim('"').Equals("utf-8", StringComparison.OrdinalIgnoreCase)))
        {
            await ErrorAsync(response, HttpStatusCode.UnsupportedMediaType, "Send UTF-8 application/json.", cancellationToken).ConfigureAwait(false);
            return;
        }

        if (request.ContentLength64 > AppDefaults.McpMaxRequestBodyBytes)
        {
            await RejectLargeRequestAsync(response, cancellationToken).ConfigureAwait(false);
            return;
        }

        JsonRpcMessage? message = null;
        try
        {
            message = await ReadAsync(request, cancellationToken).ConfigureAwait(false);
            if (message is null)
            {
                throw new JsonException();
            }

            var error = McpHttpProtocol.Validate(headers, message);
            if (error is not null)
            {
                var status = error.Code == (int)McpErrorCode.MethodNotFound ? HttpStatusCode.NotFound : HttpStatusCode.BadRequest;
                await WriteErrorAsync(response, status, message, error, cancellationToken).ConfigureAwait(false);
                return;
            }

            await DispatchAsync(services, message, response, cancellationToken).ConfigureAwait(false);
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            await RejectLargeRequestAsync(response, cancellationToken).ConfigureAwait(false);
        }
        catch (JsonException)
        {
            await WriteErrorAsync(response, HttpStatusCode.BadRequest, message,
                new() { Code = (int)McpErrorCode.InvalidRequest, Message = "Expected a single valid JSON-RPC message." }, cancellationToken).ConfigureAwait(false);
        }
    }

    private static bool Accepts(HttpListenerRequest request, string mediaType) =>
        request.AcceptTypes?.Any(value => MediaTypeWithQualityHeaderValue.TryParse(value, out var parsed)
            && string.Equals(parsed.MediaType, mediaType, StringComparison.OrdinalIgnoreCase) && parsed.Quality is not 0) == true;

    private static async Task<JsonRpcMessage?> ReadAsync(HttpListenerRequest request, CancellationToken cancellationToken)
    {
        if (request.ContentLength64 >= 0)
        {
            return await JsonSerializer.DeserializeAsync<JsonRpcMessage>(
                request.InputStream, McpJsonUtilities.ProtocolOptions, cancellationToken).ConfigureAwait(false);
        }

        using var content = new StreamContent(request.InputStream);
        await content.LoadIntoBufferAsync(AppDefaults.McpMaxRequestBodyBytes, cancellationToken).ConfigureAwait(false);
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync<JsonRpcMessage>(stream, McpJsonUtilities.ProtocolOptions, cancellationToken).ConfigureAwait(false);
    }

    private static async Task DispatchAsync(
        IServiceProvider services, JsonRpcMessage message, HttpListenerResponse response, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var options = provider.GetRequiredService<IOptionsSnapshot<McpServerOptions>>().Value;
        await using var transport = new StreamableHttpServerTransport { Stateless = true };
        await using var server = McpServer.Create(transport, options, provider.GetRequiredService<ILoggerFactory>(), provider);
        using var session = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var running = server.RunAsync(session.Token);

        try
        {
            if (message is JsonRpcRequest)
            {
                response.ContentType = Events;
                response.SendChunked = true;
                response.Headers["Content-Encoding"] = "identity";
                response.Headers["X-Accel-Buffering"] = "no";
            }

            var modern = message.Context?.ProtocolVersion == McpHttpProtocol.PerRequestVersion;
            var wrote = await transport.HandlePostRequestAsync(message, response.OutputStream, modern ? SetStatus : null, session.Token).ConfigureAwait(false);
            if (!wrote)
            {
                response.StatusCode = (int)HttpStatusCode.Accepted;
                response.ContentLength64 = 0;
            }
        }
        finally
        {
            await session.CancelAsync().ConfigureAwait(false);
            try
            {
                await running.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (session.IsCancellationRequested)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        ValueTask SetStatus(JsonRpcMessage? first)
        {
            if (first is JsonRpcError { Error: { } error })
            {
                response.StatusCode = (int)McpHttpProtocol.StatusFor((McpErrorCode)error.Code);
            }

            return ValueTask.CompletedTask;
        }
    }

    private static Task RejectLargeRequestAsync(HttpListenerResponse response, CancellationToken cancellationToken)
    {
        response.KeepAlive = false;
        return ErrorAsync(response, HttpStatusCode.RequestEntityTooLarge, "Request body too large.", cancellationToken);
    }

    private static Task ErrorAsync(HttpListenerResponse response, HttpStatusCode status, string reason, CancellationToken cancellationToken) =>
        WriteErrorAsync(response, status, null, new() { Code = (int)McpErrorCode.InvalidRequest, Message = reason }, cancellationToken);

    private static Task WriteErrorAsync(
        HttpListenerResponse response, HttpStatusCode status, JsonRpcMessage? message, JsonRpcErrorDetail error, CancellationToken cancellationToken)
    {
        var reply = new JsonRpcError { Id = message is JsonRpcRequest request ? request.Id : default, Error = error };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(reply, McpJsonUtilities.ProtocolOptions);
        response.StatusCode = (int)status;
        response.ContentType = Json;
        response.SendChunked = false;
        response.ContentLength64 = bytes.Length;
        return response.OutputStream.WriteAsync(bytes, cancellationToken).AsTask();
    }

    private static Task RejectAsync(HttpListenerResponse response, HttpStatusCode status, string reason, CancellationToken cancellationToken)
    {
        var bytes = Encoding.UTF8.GetBytes(reason);
        response.StatusCode = (int)status;
        response.ContentType = "text/plain; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        return response.OutputStream.WriteAsync(bytes, cancellationToken).AsTask();
    }
}
