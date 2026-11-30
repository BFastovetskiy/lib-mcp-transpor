using McpHosting.Configuration;
using McpHosting.Http;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace McpHosting.Tests.Hosting;

public class McpHostTests
{
    private static McpHostingOptions Options() => new() { ServerName = "test-server" };

    [Fact]
    public void HttpTransportWithoutFactory_ThrowsWithInstruction()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => McpHost.Create(["--transport", "http"], Options()));

        Assert.Contains("HttpTransportFactory", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void HttpTransportWithoutFactory_WithHelp_DoesNotThrow()
    {
        var host = McpHost.Create(["--help", "--transport", "http"], Options());

        Assert.True(host.IsHttpTransport);
    }

    [Fact]
    public void HttpTransportWithFactory_CreatesBuilder()
    {
        var host = McpHost.Create(["--transport", "http"], Options(), new HttpTransportFactory());

        Assert.True(host.IsHttpTransport);
        Assert.Equal(TransportKind.Http, host.Transport);
    }

    [Fact]
    public void MapHttpGet_OnStdioTransport_Throws()
    {
        var host = McpHost.Create([], Options());

        var exception = Assert.Throws<InvalidOperationException>(
            () => host.MapHttpGet("/metrics", _ => Task.CompletedTask));

        Assert.Contains("HTTP transport", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConfigureMcpServer_ComposesAfterLibraryConfiguration()
    {
        var host = McpHost.Create([], Options());

        host.ConfigureMcpServer(options =>
        {
            options.Capabilities ??= new ServerCapabilities();
            options.Capabilities.Experimental = new Dictionary<string, object>
            {
                // The SDK serializes object values only as JsonElement.
                ["echo"] = System.Text.Json.JsonSerializer.SerializeToElement(new { enabled = true }),
            };
            options.ServerInstructions = "consumer override";
        });

        using var provider = host.Services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<McpServerOptions>>().Value;

        // The library configuration is preserved...
        Assert.Equal("test-server", options.ServerInfo?.Name);

        // ...and the consumer configuration was applied after it.
        Assert.Equal("consumer override", options.ServerInstructions);
        Assert.NotNull(options.Capabilities?.Experimental);
        Assert.True(options.Capabilities!.Experimental!.ContainsKey("echo"));
    }

    [Fact]
    public void ConfigureMcpServer_RejectsNull()
    {
        var host = McpHost.Create([], Options());

        Assert.Throws<ArgumentNullException>(() => host.ConfigureMcpServer(null!));
    }
}
