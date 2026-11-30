using System.Diagnostics;
using System.Net;
using System.Text.Json;

namespace McpHosting.Tests.Integration;

/// <summary>
/// Integration tests of the HTTP transport on a real Kestrel: conformance handshake,
/// endpoint guard, bearer/X-Api-Key authentication, and refusal to start on an unsafe bind.
/// </summary>
public class HttpConformanceTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private const string InitializeRequest =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"http-conformance-test","version":"1.0.0"}}}""";

    private const string InitializedNotification =
        """{"jsonrpc":"2.0","method":"notifications/initialized"}""";

    private const string ToolsListRequest =
        """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""";

    [Fact]
    public async Task HttpServer_CompletesMcpHandshake()
    {
        await using var server = await TestServerProcess.StartAsync();
        using var client = server.CreateClient();

        var initialize = await McpTestHttp.PostAsync(client, InitializeRequest);
        Assert.Equal(HttpStatusCode.OK, initialize.Status);

        using (var document = JsonDocument.Parse(McpTestHttp.ExtractPayload(initialize.Body)))
        {
            var result = document.RootElement.GetProperty("result");
            Assert.Equal("echo-server", result.GetProperty("serverInfo").GetProperty("name").GetString());
        }

        var notification = await McpTestHttp.PostAsync(client, InitializedNotification);
        Assert.InRange((int)notification.Status, 200, 299);

        var tools = await McpTestHttp.PostAsync(client, ToolsListRequest);
        Assert.Equal(HttpStatusCode.OK, tools.Status);

        using (var document = JsonDocument.Parse(McpTestHttp.ExtractPayload(tools.Body)))
        {
            Assert.True(
                document.RootElement.TryGetProperty("result", out var result),
                $"tools/list failed: {tools.Body}");
            Assert.True(result.GetProperty("tools").GetArrayLength() > 0);
        }
    }

    [Fact]
    public async Task Guard_RejectsGetAndForeignOrigin_ButAllowsLoopbackOrigin()
    {
        await using var server = await TestServerProcess.StartAsync();
        using var client = server.CreateClient();

        var get = await client.GetAsync("/mcp");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);

        var allowValues = get.Headers.TryGetValues("Allow", out var headerAllow)
            ? headerAllow
            : get.Content.Headers.TryGetValues("Allow", out var contentAllow)
                ? contentAllow
                : null;

        Assert.NotNull(allowValues);
        Assert.Contains("POST", allowValues);

        var foreignOrigin = await McpTestHttp.PostAsync(client, InitializeRequest, origin: "http://evil.example");
        Assert.Equal(HttpStatusCode.Forbidden, foreignOrigin.Status);

        var loopbackOrigin = await McpTestHttp.PostAsync(client, InitializeRequest, origin: "http://localhost:5173");
        Assert.Equal(HttpStatusCode.OK, loopbackOrigin.Status);
    }

    [Fact]
    public async Task Auth_RequiresToken_AndAcceptsBearerAndApiKey()
    {
        await using var server = await TestServerProcess.StartAsync(["--auth-token", "test-secret"]);
        using var client = server.CreateClient();

        var anonymous = await McpTestHttp.PostAsync(client, InitializeRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.Status);
        Assert.Contains("Bearer", anonymous.WwwAuthenticate);

        var wrong = await McpTestHttp.PostAsync(client, InitializeRequest, bearer: "wrong-secret");
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.Status);

        var bearer = await McpTestHttp.PostAsync(client, InitializeRequest, bearer: "test-secret");
        Assert.Equal(HttpStatusCode.OK, bearer.Status);

        var apiKey = await McpTestHttp.PostAsync(client, InitializeRequest, apiKey: "test-secret");
        Assert.Equal(HttpStatusCode.OK, apiKey.Status);

        // Health paths are excluded from authentication: expect a status other than 401.
        var health = await client.GetAsync("/health");
        Assert.NotEqual(HttpStatusCode.Unauthorized, health.StatusCode);
    }

    [Fact]
    public async Task ConfigureMcpServer_AddsCustomCapabilityToInitializeResult()
    {
        await using var server = await TestServerProcess.StartAsync(
            environment: new Dictionary<string, string> { ["ECHO_DEMO_EXPERIMENTAL"] = "1" });

        using var client = server.CreateClient();

        var initialize = await McpTestHttp.PostAsync(client, InitializeRequest);
        Assert.Equal(HttpStatusCode.OK, initialize.Status);

        using var document = JsonDocument.Parse(McpTestHttp.ExtractPayload(initialize.Body));

        Assert.True(
            document.RootElement.TryGetProperty("result", out var result),
            $"initialize failed: {initialize.Body}");

        Assert.True(result.TryGetProperty("capabilities", out var capabilities), $"no capabilities: {initialize.Body}");
        Assert.True(capabilities.TryGetProperty("experimental", out var experimental), $"no experimental capability: {initialize.Body}");

        Assert.True(experimental.TryGetProperty("echo", out var echo), $"unexpected capabilities: {experimental}");
        Assert.True(echo.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task NonLoopbackBindWithoutToken_RefusesToStart()
    {
        var port = TestServerProcess.GetFreePort();
        var startInfo = TestServerProcess.CreateStartInfo(
            "--transport", "http", "--host", "0.0.0.0", "--port", port.ToString());

        using var process = Process.Start(startInfo)!;
        var stderrTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync().WaitAsync(Timeout);
        var stderr = await stderrTask.WaitAsync(Timeout);

        Assert.Equal(4, process.ExitCode);
        Assert.Contains("Refusing to expose an unauthenticated MCP endpoint", stderr, StringComparison.Ordinal);
        Assert.Contains("--allow-unauthenticated", stderr, StringComparison.Ordinal);
    }
}
