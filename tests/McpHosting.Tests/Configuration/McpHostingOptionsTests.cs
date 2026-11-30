using McpHosting.Configuration;
using Microsoft.Extensions.Logging;

namespace McpHosting.Tests.Configuration;

public class McpHostingOptionsTests
{
    private static McpHostingOptions Valid() => new() { ServerName = "test-server" };

    [Fact]
    public void Defaults_AreStrict()
    {
        var options = Valid();

        Assert.Equal(TransportKind.Stdio, options.Transport);
        Assert.Equal("127.0.0.1", options.Host);
        Assert.Equal(5000, options.Port);
        Assert.Null(options.Urls);
        Assert.Equal("/mcp", options.McpPath);
        Assert.True(options.StatelessHttp);
        Assert.Equal(LogLevel.Warning, options.LogLevel);
        Assert.Equal(10, options.ShutdownTimeoutSeconds);
        Assert.False(options.AutoDiscoverConfigFile);

        Assert.False(options.Auth.IsEnabled);
        Assert.True(options.Auth.RejectNonLoopbackWithoutToken);
        Assert.False(options.Auth.AllowUnauthenticated);
        Assert.True(options.Guard.ValidateOriginOnLoopback);
        Assert.True(options.Guard.RequirePostOnly);

        Assert.False(options.RateLimiting.Enabled);
        Assert.True(options.Health.Enabled);
    }

    [Fact]
    public void Validate_DefaultOptions_ReturnsNoErrors()
    {
        Assert.Empty(Valid().Validate());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2999)]
    [InlineData(65536)]
    public void Validate_RejectsInvalidPort(int port)
    {
        var options = Valid();
        options.Port = port;

        Assert.Contains(options.Validate(), error => error.Contains("Port", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(3000)]
    [InlineData(65535)]
    public void Validate_AcceptsPortRangeBoundaries(int port)
    {
        var options = Valid();
        options.Port = port;

        Assert.Empty(options.Validate());
    }

    [Fact]
    public void Validate_RejectsEmptyServerName()
    {
        var options = new McpHostingOptions { ServerName = " " };

        Assert.Contains(options.Validate(), error => error.Contains("ServerName", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("mcp")]
    [InlineData("/mcp/")]
    public void Validate_RejectsInvalidMcpPath(string path)
    {
        var options = Valid();
        options.McpPath = path;

        Assert.Contains(options.Validate(), error => error.Contains("McpPath", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsNonHttpUrls()
    {
        var options = Valid();
        options.Urls = "ftp://example.com";

        Assert.Contains(options.Validate(), error => error.Contains("Urls", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("http://example.com/base")]
    [InlineData("http://example.com/?token=1")]
    [InlineData("http://example.com/#fragment")]
    public void Validate_RejectsUrlsWithPathQueryOrFragment(string urls)
    {
        var options = Valid();
        options.Urls = urls;

        Assert.Contains(options.Validate(), error => error.Contains("Urls", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("http://example.com:2999")]
    public void Validate_RejectsUrlsWithPortBelowRange(string urls)
    {
        var options = Valid();
        options.Urls = urls;

        Assert.Contains(options.Validate(), error => error.Contains("Urls", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_AcceptsUrlsWithoutExplicitPort()
    {
        var options = Valid();
        options.Urls = "https://example.com";

        Assert.Empty(options.Validate());
    }

    [Fact]
    public void Validate_RejectsMcpPathOverlappingHealthPath()
    {
        var options = Valid();
        options.McpPath = "/health/mcp";

        Assert.Contains(options.Validate(), error => error.Contains("McpPath", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsAuthExclusionCoveringMcpEndpoint()
    {
        var options = Valid();
        options.Auth.ExcludedPaths = ["/mcp"];

        Assert.Contains(options.Validate(), error => error.Contains("ExcludedPaths", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsRateLimitExclusionCoveringMcpEndpoint()
    {
        var options = Valid();
        options.RateLimiting.ExcludedPaths = ["/mcp"];

        Assert.Contains(options.Validate(), error => error.Contains("ExcludedPaths", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsRootPathInAuthExclusions()
    {
        var options = Valid();
        options.Auth.ExcludedPaths = ["/"];

        Assert.Contains(options.Validate(), error => error.Contains("root path", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsInvalidConfigFileName()
    {
        var options = Valid();
        options.AutoDiscoverConfigFile = true;
        options.ConfigFileName = "sub/dir/config.json";

        Assert.Contains(options.Validate(), error => error.Contains("ConfigFileName", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsUndefinedLogLevel()
    {
        var options = Valid();
        options.LogLevel = (LogLevel)999;

        Assert.Contains(options.Validate(), error => error.Contains("LogLevel", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsEnabledRateLimitingWithZeroPermit()
    {
        var options = Valid();
        options.RateLimiting.Enabled = true;
        options.RateLimiting.PermitLimit = 0;

        Assert.Contains(options.Validate(), error => error.Contains("PermitLimit", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsAuthExcludedPathWithoutSlash()
    {
        var options = Valid();
        options.Auth.ExcludedPaths = ["health"];

        Assert.Contains(options.Validate(), error => error.Contains("ExcludedPaths", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RejectsHealthPathWithoutSlash()
    {
        var options = Valid();
        options.Health.Path = "health";

        Assert.Contains(options.Validate(), error => error.Contains("Health:Path", StringComparison.Ordinal));
    }

    [Fact]
    public void EffectiveListenUrl_PrefersUrlsOverHostAndPort()
    {
        var options = Valid();
        Assert.Equal("http://127.0.0.1:5000", options.EffectiveListenUrl);

        options.Host = "0.0.0.0";
        options.Port = 8080;
        Assert.Equal("http://0.0.0.0:8080", options.EffectiveListenUrl);

        options.Urls = "https://example.com:8443/";
        Assert.Equal("https://example.com:8443", options.EffectiveListenUrl);
    }

    [Theory]
    [InlineData("::1", "http://[::1]:5000")]
    [InlineData("[::1]", "http://[::1]:5000")]
    [InlineData("::", "http://[::]:5000")]
    public void EffectiveListenUrl_BracketsIpv6Host(string host, string expected)
    {
        var options = Valid();
        options.Host = host;

        Assert.Equal(expected, options.EffectiveListenUrl);
    }

    [Theory]
    [InlineData("not a host!")]
    [InlineData("http://example.com")]
    public void Validate_RejectsInvalidHost(string host)
    {
        var options = Valid();
        options.Host = host;

        Assert.Contains(options.Validate(), error => error.Contains("Host", StringComparison.Ordinal));
    }

    [Fact]
    public void Auth_IsEnabledOnlyWithNonEmptyToken()
    {
        var options = Valid();
        Assert.False(options.Auth.IsEnabled);

        options.Auth.Token = "   ";
        Assert.False(options.Auth.IsEnabled);

        options.Auth.Token = "secret";
        Assert.True(options.Auth.IsEnabled);
    }

    [Fact]
    public void Validate_RejectsWhitespaceOnlyToken()
    {
        var options = Valid();
        options.Auth.Token = "   ";

        Assert.Contains(options.Validate(), error => error.Contains("Auth:Token", StringComparison.Ordinal));
    }
}
