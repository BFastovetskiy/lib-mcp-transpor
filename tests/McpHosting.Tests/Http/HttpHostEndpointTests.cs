using McpHosting.Configuration;
using McpHosting.Http;
using Microsoft.AspNetCore.Http;

namespace McpHosting.Tests.Http;

public class HttpHostEndpointTests
{
    private static readonly RequestDelegate Noop = _ => Task.CompletedTask;

    [Fact]
    public void MapGet_AcceptsCustomPath()
    {
        var host = CreateHost();

        host.MapGet("/metrics", Noop);
    }

    [Fact]
    public void MapGet_RejectsDuplicatePath()
    {
        var host = CreateHost();
        host.MapGet("/metrics", Noop);

        var exception = Assert.Throws<InvalidOperationException>(() => host.MapGet("/metrics", Noop));

        Assert.Contains("already registered", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/mcp")]
    [InlineData("/mcp/extra")]
    public void MapGet_RejectsMcpEndpoint(string path)
    {
        var host = CreateHost();

        var exception = Assert.Throws<InvalidOperationException>(() => host.MapGet(path, Noop));

        Assert.Contains("conflicts", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public void MapGet_RejectsHealthEndpoints(string path)
    {
        var host = CreateHost();

        var exception = Assert.Throws<InvalidOperationException>(() => host.MapGet(path, Noop));

        Assert.Contains("conflicts", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MapGet_RejectsPathWithoutLeadingSlash()
    {
        var host = CreateHost();

        Assert.Throws<ArgumentException>(() => host.MapGet("metrics", Noop));
    }

    [Fact]
    public void MapGet_AllowsPathWhenHealthDisabled()
    {
        var host = CreateHost(options => options.Health.Enabled = false);

        host.MapGet("/health", Noop);
    }

    private static HttpMcpServerHost CreateHost(Action<McpHostingOptions>? configure = null)
    {
        var options = new McpHostingOptions
        {
            ServerName = "test-server",
            Transport = TransportKind.Http,
        };

        configure?.Invoke(options);

        var setup = ConfigLayer.Build([], options, _ => null);
        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));

        return new HttpMcpServerHost(setup);
    }
}
