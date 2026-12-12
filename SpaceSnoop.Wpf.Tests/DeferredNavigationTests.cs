using KeepShell.Bootstrap;
using KeepShell.Services;
using KeepShell.Testing;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SpaceSnoop.Wpf.Bootstrap;
using SpaceSnoop.Wpf.Bootstrap.Schedule;
using SpaceSnoop.Wpf.Bootstrap.Storage;
using SpaceSnoop.Wpf.Mcp;
using SpaceSnoop.Wpf.ViewModels;
using SpaceSnoop.Wpf.ViewModels.Chat;
using SpaceSnoop.Wpf.ViewModels.Overview;
using SpaceSnoop.Wpf.ViewModels.Settings;
using SpaceSnoop.Wpf.ViewModels.Sync;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text.Json;

namespace SpaceSnoop.Wpf.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
[NonParallelizable]
public class DeferredNavigationTests
{
    private DirectoryInfo _root = null!;
    private ISettingsStore _settings = null!;
    private KeepShellLogging _logging = null!;
    private ServiceProvider _services = null!;

    [SetUp]
    public void SetUp()
    {
        _ = TestApplication.Ensure(AppResources.Sources);
        AppThemes.Register(typeof(App).Assembly);
        _root = Directory.CreateTempSubdirectory("spacesnoop-navigation-");
        _settings = new MemorySettings();
        _settings.SetBool(SettingsKeys.UpdateCheckOnStartup, false);
        _logging = KeepShellLogging.Bootstrap(new() { LogsDirectory = _root.FullName, FileNamePrefix = AppInfo.LogFilePrefix });
        _services = App.ConfigureServices(_settings, _logging);
    }

    [TearDown]
    public void TearDown()
    {
        _services.Dispose();
        _logging.Dispose();
        _root.Delete(true);
    }

    [TestCase(SectionKey.Scan)]
    [TestCase(SectionKey.Overview)]
    public void Последняя_страница_определяет_когда_создаётся_обзор(string lastPage)
    {
        _settings.SetEnum(SettingsKeys.StartupPage, StartupPage.LastUsed);
        _settings.SetValue(SettingsKeys.LastPage, lastPage);
        var tracked = new TrackingProvider(_services);
        var shell = ActivatorUtilities.CreateInstance<ShellViewModel>(_services, new DeferredPage<OverviewViewModel>(tracked));
        var item = shell.Sections.Single(x => x.Key == SectionKey.Overview);

        Assert.That(shell.CurrentSectionKey, Is.EqualTo(lastPage));
        Assert.That(tracked.Resolutions, Is.EqualTo(lastPage == SectionKey.Overview ? 1 : 0));

        shell.SelectCommand.Execute(item);
        var overview = _services.GetRequiredService<OverviewViewModel>();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(shell.Selected, Is.SameAs(item));
            Assert.That(shell.CurrentPageHeader, Is.SameAs(overview));
            Assert.That(shell.CurrentPageRefresh, Is.SameAs(overview));
            Assert.That(shell.CurrentPageStatus, Is.SameAs(overview));
        }
    }

    [Test]
    public void Первый_переход_в_обзор_показывает_ранее_завершённое_сравнение()
    {
        var profile = new SyncProfile
        {
            Id = "one",
            Name = "Первый",
            Left = _root.CreateSubdirectory("left").FullName,
            Right = _root.CreateSubdirectory("right").FullName,
        };
        SyncProfileStore.Save(_settings, [profile]);
        var shell = _services.GetRequiredService<ShellViewModel>();
        var sync = _services.GetRequiredService<SyncViewModel>();
        sync.ApplyProfile(profile);
        VisualTestHost.Run(() => sync.Operations.CompareCommand.ExecuteAsync(null));

        Assert.That(sync.Operations.Result, Is.Not.Null);
        Assert.That(shell.TryNavigate(SectionKey.Overview), Is.True);
        var overview = _services.GetRequiredService<OverviewViewModel>();
        Assert.That(overview.Rows.Rows.Single().Comparison, Is.SameAs(sync.Operations.Result));
    }

    [Test]
    public void Настройки_и_чат_запускают_сервер_только_при_включении_MCP()
    {
        var server = _services.GetRequiredService<McpServerController>();
        server.Apply();
        var settings = _services.GetRequiredService<SettingsViewModel>();
        var chat = _services.GetRequiredService<ChatViewModel>();
        var preferences = _services.GetRequiredService<McpPreferences>();
        preferences.Port = McpHttpTests.FreePort();

        preferences.RegenerateToken();
        Assert.That(settings.McpServer, Is.SameAs(chat.Gates.McpServer));
        Assert.That(settings.McpServer, Is.SameAs(server));
        Assert.That(server.CreatedHost, Is.Null);
        Assert.That(_services.GetRequiredService<Lazy<McpBridge>>().IsValueCreated, Is.False);

        VisualTestHost.Run(async () =>
        {
            await ApplyAndWaitAsync(() => preferences.Enabled = true, () => server.IsRunning);
            Assert.That(server.Endpoint, Is.EqualTo($"http://127.0.0.1:{preferences.Port}{AppDefaults.McpEndpointPath}"));
            var host = server.CreatedHost;
            await ApplyAndWaitAsync(() => preferences.Token = string.Empty, () => server.LastError is not null);
            Assert.That(server.IsRunning, Is.False);
            await ApplyAndWaitAsync(preferences.RegenerateToken, () => server.IsRunning && server.LastError is null);
            await ApplyAndWaitAsync(() => preferences.Enabled = false, () => server.Endpoint is null);
            Assert.That(server.CreatedHost, Is.SameAs(host));
        });
    }

    [TestCase("2025-03-26", false)]
    [TestCase("2025-06-18", true)]
    [TestCase("2025-11-25", false)]
    [TestCase("2026-07-28", true)]
    public void Клиент_MCP_получает_инструменты_и_состояние_приложения(string version, bool duplicates)
    {
        _settings.SetBool(SettingsKeys.ScanDuplicatesEnabled, duplicates);
        RunClient(version, async client =>
        {
            var tools = await client.ListToolsAsync();
            var state = await client.CallToolAsync("get_app_state");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(client.NegotiatedProtocolVersion, Is.EqualTo(version));
                Assert.That(tools.Any(tool => tool.Name == "find_duplicates"), Is.EqualTo(duplicates));
                Assert.That(state.IsError, Is.Not.True);
                Assert.That(((TextContentBlock)state.Content.Single()).Text, Does.Contain(AppInfo.Version));
            }
        });
    }

    [Test]
    public void MCP_готовит_обезличенный_снимок_и_отклоняет_чужой_идентификатор()
    {
        RunClient("2026-07-28", async client =>
        {
            var prepared = await client.CallToolAsync("prepare_diagnostics");
            Assert.That(prepared.IsError, Is.Not.True);
            using var preview = JsonDocument.Parse(((TextContentBlock)prepared.Content.Single()).Text);
            Assert.That(preview.RootElement.GetProperty("rawPaths").GetBoolean(), Is.False);
            Assert.That(preview.RootElement.GetProperty("captureId").GetString(), Is.Not.Empty);
            var rejected = await client.CallToolAsync("save_diagnostics", new Dictionary<string, object?> { ["captureId"] = "unknown" });
            Assert.That(rejected.IsError, Is.True);
        });
    }

    [Test]
    public void Токен_MCP_не_даёт_разрешения_на_изменения()
    {
        RunClient("2025-11-25", async client =>
        {
            var result = await client.CallToolAsync("mark_for_deletion", new Dictionary<string, object?> { ["paths"] = new[] { _root.FullName } });
            Assert.That(result.IsError, Is.True);
            Assert.That(((TextContentBlock)result.Content.Single()).Text, Does.Contain("Mutating operations are disabled"));
        });
    }

    [Test]
    public void Занятый_порт_показан_в_настройках_и_смена_порта_запускает_сервер()
    {
        using var busy = new TcpListener(IPAddress.Loopback, 0);
        busy.Start();
        var port = ((IPEndPoint)busy.LocalEndpoint).Port;
        var preferences = _services.GetRequiredService<McpPreferences>();
        preferences.Port = port;
        var server = _services.GetRequiredService<McpServerController>();

        VisualTestHost.Run(async () =>
        {
            await ApplyAndWaitAsync(() => preferences.Enabled = true, () => server.LastError is not null || server.IsRunning);
            Assert.That(server.LastError, Does.Contain(port.ToString()));
            Assert.That(server.IsRunning, Is.False);
            Assert.That(preferences.Port, Is.EqualTo(port));

            var next = McpHttpTests.FreePort();
            await ApplyAndWaitAsync(() => preferences.Port = next, () => server.IsRunning);
            Assert.That(server.LastError, Is.Null);
            var oldToken = preferences.Token;
            var stopped = false;
            await ApplyAndWaitAsync(preferences.RegenerateToken, () =>
            {
                stopped |= !server.IsRunning;
                return stopped && server.IsRunning;
            });

            using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false });
            using var rejected = await McpHttpTests.PostAsync(http, server.Endpoint!, oldToken);
            using var accepted = await McpHttpTests.PostAsync(http, server.Endpoint!, preferences.Token);
            Assert.That(rejected.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
            Assert.That(accepted.StatusCode, Is.EqualTo(HttpStatusCode.OK));

            await ApplyAndWaitAsync(() => preferences.Enabled = false, () => server.Endpoint is null);
            using var released = new TcpListener(IPAddress.Loopback, next);
            released.Start();
        });
    }

    private void RunClient(string version, Func<McpClient, Task> check)
    {
        var preferences = _services.GetRequiredService<McpPreferences>();
        preferences.Port = McpHttpTests.FreePort();
        var server = _services.GetRequiredService<McpServerController>();
        VisualTestHost.Run(async () =>
        {
            await ApplyAndWaitAsync(() => preferences.Enabled = true, () => server.IsRunning || server.LastError is not null);
            Assert.That(server.LastError, Is.Null);
            using var http = new HttpClient(new SocketsHttpHandler { UseProxy = false });
            await using var transport = new HttpClientTransport(new()
            {
                Endpoint = new Uri(server.Endpoint!),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = "Bearer " + preferences.Token },
            }, http);
            await using var client = await McpClient.CreateAsync(transport, new McpClientOptions { ProtocolVersion = version });
            await check(client);
        });
    }

    private async Task ApplyAndWaitAsync(Action change, Func<bool> reached)
    {
        var server = _services.GetRequiredService<McpServerController>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (reached())
            {
                completed.TrySetResult();
            }
        }

        server.PropertyChanged += OnChanged;
        try
        {
            change();
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            server.PropertyChanged -= OnChanged;
        }
    }

    private sealed class TrackingProvider(IServiceProvider services) : IServiceProvider
    {
        public int Resolutions { get; private set; }

        public object? GetService(Type serviceType)
        {
            Resolutions++;
            return services.GetService(serviceType);
        }
    }
}
