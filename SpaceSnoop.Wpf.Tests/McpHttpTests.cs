using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Mcp;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
[NonParallelizable]
public class McpHttpTests
{
    private const string List = """{"jsonrpc":"2.0","id":7,"method":"tools/list"}""";
    private const string Wait = """{"jsonrpc":"2.0","id":1,"method":"tools/call","params":{"name":"wait"}}""";
    private const string Initialize = """{"jsonrpc":"2.0","id":7,"method":"initialize","params":{"protocolVersion":"2025-03-26"}}""";
    private const string Accept = "application/json, text/event-stream";
    private const string Call = """
        {"jsonrpc":"2.0","id":7,"method":"tools/call","params":{"name":"wait","_meta":{
          "io.modelcontextprotocol/protocolVersion":"2026-07-28","io.modelcontextprotocol/clientCapabilities":{}}}}
        """;

    private readonly string _token = RandomNumberGenerator.GetHexString(32);
    private McpHttpListener _server = null!;
    private HttpClient _client = null!;
    private PendingCall _pending = null!;

    [SetUp]
    public void SetUp()
    {
        _pending = new PendingCall();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped(_ => new CallScope(_pending));
        services.AddMcpServer().WithTools<WaitTools>();
        _server = new McpHttpListener(FreePort(), _token, services, NullLogger.Instance);
        _client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
    }

    [TearDown]
    public async Task TearDown()
    {
        _client.Dispose();
        await _server.DisposeAsync();
    }

    [TestCase(null, null, HttpStatusCode.Unauthorized)]
    [TestCase("invalid", null, HttpStatusCode.Unauthorized)]
    [TestCase("valid", "https://example.org", HttpStatusCode.Forbidden)]
    [TestCase("valid", "http://localhost:3000", HttpStatusCode.OK)]
    public async Task Заголовки_доступа_проверяются_до_вызова_инструмента(string? token, string? origin, HttpStatusCode expected)
    {
        using var request = Request(_server.Endpoint, token == "valid" ? _token : token, List);
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [TestCase("GET", "/mcp", HttpStatusCode.MethodNotAllowed)]
    [TestCase("DELETE", "/mcp", HttpStatusCode.MethodNotAllowed)]
    [TestCase("POST", "/other", HttpStatusCode.NotFound)]
    public async Task Доступен_только_POST_по_адресу_MCP(string method, string path, HttpStatusCode expected)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), new Uri(new Uri(_server.Endpoint), path));
        request.Headers.Add(McpAuth.TokenHeader, _token);
        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(expected));
    }

    [Test]
    public async Task Чужое_имя_в_Host_не_даёт_доступ_даже_с_токеном()
    {
        using var request = Request(_server.Endpoint, _token, List);
        request.Headers.Host = $"example.org:{_server.Port}";
        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
    }

    [TestCase("Origin: https://example.org\r\nOrigin: http://localhost")]
    [TestCase("Origin: http://localhost\r\nOrigin: https://example.org")]
    [TestCase("X-SpaceSnoop-Token: invalid")]
    [TestCase("Mcp-Protocol-Version: 2025-03-26\r\nMcp-Protocol-Version: 2025-06-18")]
    public async Task Неоднозначные_заголовки_отклоняются(string extra)
    {
        using var client = new TcpClient();
        var stream = await SendRawAsync(client, List, extra);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        Assert.That(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)), Does.StartWith("HTTP/1.1 4"));
    }

    [Test]
    public async Task Уведомление_принимается_без_тела_ответа()
    {
        using var request = Request(_server.Endpoint, _token, """{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        request.Headers.TransferEncodingChunked = true;
        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Accepted));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
    }

    [TestCase("{", Accept, "application/json", HttpStatusCode.BadRequest)]
    [TestCase("[]", Accept, "application/json", HttpStatusCode.BadRequest)]
    [TestCase("null", Accept, "application/json", HttpStatusCode.BadRequest)]
    [TestCase(List, "application/json", "application/json", HttpStatusCode.NotAcceptable)]
    [TestCase(List, "application/json, text/event-stream;q=0", "application/json", HttpStatusCode.NotAcceptable)]
    [TestCase(List, Accept, "text/plain", HttpStatusCode.UnsupportedMediaType)]
    public async Task Неверный_формат_возвращает_ошибку_JSON_RPC(string body, string accept, string type, HttpStatusCode status)
    {
        using var request = Request(_server.Endpoint, _token, body, accept, type);
        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(status));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.That(json.RootElement.GetProperty("error").GetProperty("message").GetString(), Is.Not.Empty);
    }

    [TestCase("invalid", null, null, List, McpErrorCode.UnsupportedProtocolVersion)]
    [TestCase("2025-11-25", null, null, Initialize, McpErrorCode.HeaderMismatch)]
    [TestCase("2026-07-28", "initialize", null, Initialize, McpErrorCode.HeaderMismatch)]
    [TestCase("2026-07-28", "tools/list", null, List, McpErrorCode.InvalidParams)]
    [TestCase("2026-07-28", null, "wait", Call, McpErrorCode.HeaderMismatch)]
    [TestCase("2026-07-28", "tools/list", "wait", Call, McpErrorCode.HeaderMismatch)]
    [TestCase("2026-07-28", "tools/call", "other", Call, McpErrorCode.HeaderMismatch)]
    [TestCase("2026-07-28", "tools/call", null, Call, McpErrorCode.HeaderMismatch)]
    public async Task Ошибка_маршрутизации_сохраняет_номер_запроса(string version, string? method, string? name, string body, McpErrorCode code)
    {
        using var request = Request(_server.Endpoint, _token, body);
        request.Headers.Add("Mcp-Protocol-Version", version);
        if (method is not null)
        {
            request.Headers.Add("Mcp-Method", method);
        }

        if (name is not null)
        {
            request.Headers.Add("Mcp-Name", name);
        }

        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        var error = JsonSerializer.Deserialize<JsonRpcError>(await response.Content.ReadAsStringAsync(), McpJsonUtilities.ProtocolOptions);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(error!.Id.ToString(), Is.EqualTo("7"));
            Assert.That(error.Error.Code, Is.EqualTo((int)code));
            Assert.That(_pending.Started.Task.IsCompleted, Is.False);
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Превышение_размера_отклоняется_и_для_потокового_тела(bool chunked)
    {
        using var request = Request(_server.Endpoint, _token, new string(' ', AppDefaults.McpMaxRequestBodyBytes + 1));
        request.Headers.TransferEncodingChunked = chunked;
        request.Headers.ExpectContinue = true;
        using var response = await _client.SendAsync(request);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
    }

    [Test]
    public async Task Долгий_вызов_не_блокирует_другие_запросы_и_отменяется_при_остановке()
    {
        using var request = Request(_server.Endpoint, _token, Wait);
        var pending = _client.SendAsync(request);
        await _pending.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var response = await PostAsync(_client, _server.Endpoint, _token);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(response.Content.Headers.ContentType?.MediaType, Is.EqualTo("text/event-stream"));
        Assert.That(response.Headers.Contains("Mcp-Session-Id"), Is.False);
        await _server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(_pending.Cancelled, Is.True);
        Assert.That(_pending.Disposed.Task.IsCompleted, Is.True);
        try
        {
            using var interrupted = await pending;
            Assert.That(interrupted.IsSuccessStatusCode, Is.False);
        }
        catch (HttpRequestException)
        {
            Assert.That(pending.IsFaulted, Is.True);
        }
    }

    [Test]
    public async Task После_разрыва_соединения_завершённый_вызов_освобождает_ресурсы()
    {
        using (var client = new TcpClient())
        {
            await SendRawAsync(client, Wait);
            await _pending.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }

        _pending.Release.TrySetResult();
        await _pending.Disposed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        using var response = await PostAsync(_client, _server.Endpoint, _token);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }

    [Test]
    public async Task Остановка_не_ждёт_пока_клиент_дошлёт_тело_запроса()
    {
        using var client = new TcpClient();
        var stream = await SendRawAsync(client, "", "Expect: 100-continue", 300);
        using var reader = new StreamReader(stream, Encoding.ASCII);
        Assert.That(await reader.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)), Is.EqualTo("HTTP/1.1 100 Continue"));
        await stream.WriteAsync("{"u8.ToArray());
        await _server.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(_server.Completion.IsCompletedSuccessfully, Is.True);
    }

    private async Task<NetworkStream> SendRawAsync(TcpClient client, string body, string? extra = null, int? length = null)
    {
        await client.ConnectAsync(IPAddress.Loopback, _server.Port);
        var stream = client.GetStream();
        var headers = $"POST /mcp HTTP/1.1\r\nHost: 127.0.0.1:{_server.Port}\r\n{McpAuth.TokenHeader}: {_token}\r\n"
            + $"Accept: {Accept}\r\nContent-Type: application/json\r\nContent-Length: {length ?? body.Length}\r\n";
        if (extra is not null)
        {
            headers += extra + "\r\n";
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(headers + "\r\n" + body));
        return stream;
    }

    internal static int FreePort()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        return ((IPEndPoint)socket.LocalEndpoint).Port;
    }

    internal static async Task<HttpResponseMessage> PostAsync(HttpClient client, string endpoint, string token)
    {
        using var request = Request(endpoint, token, List);
        return await client.SendAsync(request);
    }

    private static HttpRequestMessage Request(string endpoint, string? token, string body, string accept = Accept, string type = "application/json")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new StringContent(body, Encoding.UTF8, type) };
        request.Headers.Add("Accept", accept);
        if (token is not null)
        {
            request.Headers.Add(McpAuth.TokenHeader, token);
        }

        return request;
    }

    private sealed class PendingCall
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Disposed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Cancelled { get; set; }
    }

    private sealed class CallScope(PendingCall pending) : IDisposable
    {
        public PendingCall State { get; } = pending;

        public void Dispose() => State.Disposed.TrySetResult();
    }

    private sealed class WaitTools
    {
        private WaitTools()
        {
        }

        [McpServerTool(Name = "wait")]
        public static async Task<string> WaitAsync(CallScope scope, CancellationToken cancellationToken)
        {
            var pending = scope.State;
            pending.Started.TrySetResult();
            try
            {
                await pending.Release.Task.WaitAsync(cancellationToken);
                return string.Empty;
            }
            finally
            {
                pending.Cancelled = cancellationToken.IsCancellationRequested;
            }
        }
    }
}
