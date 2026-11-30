using System.Net;
using System.Text.Json;

namespace McpHosting.Tests.Integration;

/// <summary>Health endpoints, rate limiting, and metrics export on a real HTTP server.</summary>
public class HttpOperationsTests
{
    private const string InitializeRequest =
        """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"http-operations-test","version":"1.0.0"}}}""";

    private const string InitializedNotification =
        """{"jsonrpc":"2.0","method":"notifications/initialized"}""";

    private const string ToolsListRequest =
        """{"jsonrpc":"2.0","id":2,"method":"tools/list"}""";

    [Fact]
    public async Task Health_EndpointsReportOkAndReady()
    {
        await using var server = await TestServerProcess.StartAsync();
        using var client = server.CreateClient();

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Contains("\"status\":\"ok\"", await health.Content.ReadAsStringAsync(), StringComparison.Ordinal);

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);

        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(HttpStatusCode.OK, ready.StatusCode);
        Assert.Contains("\"status\":\"ready\"", await ready.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RateLimiting_Returns429_ButHealthIsExcluded()
    {
        await using var server = await TestServerProcess.StartAsync(
            environment: new Dictionary<string, string>
            {
                ["ECHO_RATE_LIMIT_ENABLED"] = "true",
                ["ECHO_RATE_LIMIT_PERMIT"] = "1",
                ["ECHO_RATE_LIMIT_WINDOW_SECONDS"] = "60",
            });

        using var client = server.CreateClient();

        var first = await McpTestHttp.PostAsync(client, InitializeRequest);
        Assert.Equal(HttpStatusCode.OK, first.Status);

        var second = await McpTestHttp.PostAsync(client, InitializeRequest);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.Status);

        var health = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
    }

    [Fact]
    public async Task Metrics_ExposeToolCallsAndDuration()
    {
        await using var server = await TestServerProcess.StartAsync();
        using var client = server.CreateClient();

        await McpTestHttp.PostAsync(client, InitializeRequest);
        await McpTestHttp.PostAsync(client, InitializedNotification);

        var tools = await McpTestHttp.PostAsync(client, ToolsListRequest);
        string toolName;
        using (var document = JsonDocument.Parse(McpTestHttp.ExtractPayload(tools.Body)))
        {
            toolName = document.RootElement
                .GetProperty("result")
                .GetProperty("tools")[0]
                .GetProperty("name")
                .GetString()!;
        }

        var callJson = JsonSerializer.Serialize(new
        {
            jsonrpc = "2.0",
            id = 3,
            method = "tools/call",
            @params = new { name = toolName, arguments = new { text = "hello" } },
        });

        var call = await McpTestHttp.PostAsync(client, callJson);

        Assert.Equal(HttpStatusCode.OK, call.Status);
        Assert.DoesNotContain("\"error\"", McpTestHttp.ExtractPayload(call.Body), StringComparison.Ordinal);

        var metrics = await client.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, metrics.StatusCode);

        var exposition = await metrics.Content.ReadAsStringAsync();

        Assert.Contains("echo_tool_calls_total", exposition, StringComparison.Ordinal);
        Assert.Contains($"tool=\"{toolName}\"", exposition, StringComparison.Ordinal);
        Assert.Contains("status=\"success\"", exposition, StringComparison.Ordinal);
        Assert.Contains("echo_tool_call_duration_seconds_count", exposition, StringComparison.Ordinal);
    }
}
