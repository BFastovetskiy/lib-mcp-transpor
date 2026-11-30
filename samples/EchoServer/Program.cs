using System.ComponentModel;
using System.Text.Json;
using McpHosting;
using McpHosting.Configuration;
using McpHosting.Http;
using McpHosting.Observability;
using McpHosting.Prometheus;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace EchoServer;

/// <summary>
/// Minimal server built on the library: both transports, stdio and Streamable HTTP.
/// stdio is verified by StdoutPurityTests, HTTP by HttpConformanceTests.
/// </summary>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        var host = McpHost.Create(args, new McpHostingOptions
        {
            ServerName = "echo-server",
            ServerTitle = "Echo MCP Server",
            ServerInstructions = "Returns the text it receives. Smoke-test server for the McpHosting library.",
            EnvPrefix = "ECHO",
            Port = 8807,
        }, new HttpTransportFactory());

        // HTTP-only: tool call metrics and their export. There are no endpoints in stdio mode.
        if (host.IsHttpTransport)
        {
            var observer = new PrometheusToolCallObserver("echo");
            host.Services.AddSingleton<IToolCallObserver>(observer);

            host.MapHttpGet("/metrics", async context =>
            {
                context.Response.ContentType = "text/plain; version=0.0.4; charset=utf-8";
                await observer.Registry.CollectAndExportAsTextAsync(context.Response.Body, context.RequestAborted);
            });
        }

        // Demonstration of McpServerOptions customization; enabled by an environment variable
        // and verified by the ConfigureMcpServer_AddsCustomCapabilityToInitializeResult integration test.
        if (Environment.GetEnvironmentVariable("ECHO_DEMO_EXPERIMENTAL") == "1")
        {
            host.ConfigureMcpServer(options =>
            {
                options.Capabilities ??= new ServerCapabilities();
                options.Capabilities.Experimental = new Dictionary<string, object>
                {
                    // object values are serialized by the SDK only as JsonElement.
                    ["echo"] = JsonSerializer.SerializeToElement(new { enabled = true }),
                };
            });
        }

        host.WithToolsFromAssembly();
        return await host.RunAsync();
    }
}

/// <summary>The sample server's only tool.</summary>
[McpServerToolType]
public static class EchoTools
{
    /// <summary>Returns the provided text unchanged.</summary>
    [McpServerTool, Description("Echoes the provided text back to the caller.")]
    public static string Echo(string text) => text;
}
