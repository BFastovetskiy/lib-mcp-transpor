using McpHosting.Configuration;

namespace McpHosting.Tests.Configuration;

public class UsageTextTests
{
    private static McpHostingOptions Options() => new()
    {
        ServerName = "sample-server",
        ServerTitle = "Sample MCP Server",
        EnvPrefix = "SAMPLE",
        Port = 3927,
    };

    [Fact]
    public void ContainsEveryDocumentedFlag()
    {
        var usage = UsageText.Build(Options());

        foreach (var expected in new[]
                 {
                     "--transport stdio|http",
                     "--http | --stdio",
                     "--host <name>",
                     "--port <num>",
                     "--urls <url>",
                     "--auth-token <token>",
                     "--allow-unauthenticated",
                     "--stateful | --stateless",
                     "--log <level>",
                     "--config <path>",
                     "-h, --help",
                     "-v, --version",
                 })
        {
            Assert.Contains(expected, usage, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ReflectsConfiguredPrefixDefaultsAndEndpoint()
    {
        var usage = UsageText.Build(Options());

        Assert.Contains("SAMPLE_TRANSPORT", usage, StringComparison.Ordinal);
        Assert.Contains("SAMPLE_AUTH_TOKEN", usage, StringComparison.Ordinal);
        Assert.Contains("default: 3927", usage, StringComparison.Ordinal);
        Assert.Contains("http://127.0.0.1:3927/mcp", usage, StringComparison.Ordinal);
        Assert.Contains("sample-server — Sample MCP Server", usage, StringComparison.Ordinal);
    }

    [Fact]
    public void ReportsAuthState()
    {
        var options = Options();
        Assert.Contains("HTTP auth: disabled", UsageText.Build(options), StringComparison.Ordinal);

        options.Auth.Token = "secret";
        Assert.Contains("bearer token required", UsageText.Build(options), StringComparison.Ordinal);
    }

    [Fact]
    public void MentionsStdoutInvariantAndPrecedence()
    {
        var usage = UsageText.Build(Options());

        Assert.Contains("stdout is reserved", usage, StringComparison.Ordinal);
        Assert.Contains("CLI > environment > JSON config file", usage, StringComparison.Ordinal);
    }
}
