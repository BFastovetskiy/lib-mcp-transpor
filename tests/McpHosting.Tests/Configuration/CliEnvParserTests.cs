using McpHosting;
using McpHosting.Configuration;

namespace McpHosting.Tests.Configuration;

public class CliEnvParserTests
{
    private const string S = McpHostingOptions.SectionName + ":";

    [Fact]
    public void NoArguments_ProduceNoSettingsAndNoDiagnostics()
    {
        var result = CliEnvParser.Parse([], "MCP", _ => null);

        Assert.Empty(result.Settings);
        Assert.Null(result.ConfigPath);
        Assert.Empty(result.PositionalArgs);
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.False(result.ShowHelp);
        Assert.False(result.ShowVersion);
    }

    [Fact]
    public void ParsesAllLongFlags()
    {
        var result = CliEnvParser.Parse(
            [
                "--transport=streamable-http",
                "--host", "0.0.0.0",
                "--port", "4242",
                "--urls", "http://0.0.0.0:4242",
                "--auth-token", "secret",
                "--allow-unauthenticated",
                "--stateful",
                "--log", "warn",
                "--config", @"D:\cfg.json",
            ],
            "MCP",
            _ => null);

        Assert.Empty(result.Errors);
        Assert.Equal("http", result.Settings[S + "Transport"]);
        Assert.Equal("0.0.0.0", result.Settings[S + "Host"]);
        Assert.Equal("4242", result.Settings[S + "Port"]);
        Assert.Equal("http://0.0.0.0:4242", result.Settings[S + "Urls"]);
        Assert.Equal("secret", result.Settings[S + "Auth:Token"]);
        Assert.Equal("true", result.Settings[S + "Auth:AllowUnauthenticated"]);
        Assert.Equal("false", result.Settings[S + "StatelessHttp"]);
        Assert.Equal("Warning", result.Settings[S + "LogLevel"]);
        Assert.Equal(@"D:\cfg.json", result.ConfigPath);
    }

    [Fact]
    public void InlineAndSeparateValues_AreEquivalent()
    {
        var inline = CliEnvParser.Parse(["--transport=http", "--port=9000", "--host=localhost"], "MCP", _ => null);
        var separate = CliEnvParser.Parse(["--transport", "http", "--port", "9000", "--host", "localhost"], "MCP", _ => null);

        Assert.Equal(separate.Settings, inline.Settings);
    }

    [Fact]
    public void CliOverridesEnvironment()
    {
        var result = CliEnvParser.Parse(
            ["--transport", "http", "--port", "3200"],
            "MCP",
            key => key switch
            {
                "MCP_TRANSPORT" => "stdio",
                "MCP_PORT" => "3100",
                _ => null,
            });

        Assert.Equal("http", result.Settings[S + "Transport"]);
        Assert.Equal("3200", result.Settings[S + "Port"]);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void MapsEnvironmentVariablesToConfigurationKeys()
    {
        var environment = new Dictionary<string, string?>
        {
            ["MCP_TRANSPORT"] = "streamable-http",
            ["MCP_HOST"] = "0.0.0.0",
            ["MCP_PORT"] = "3927",
            ["MCP_URLS"] = "http://0.0.0.0:3927",
            ["MCP_AUTH_TOKEN"] = "env-secret",
            ["MCP_ALLOW_UNAUTHENTICATED"] = "yes",
            ["MCP_STATELESS"] = "0",
            ["MCP_LOG"] = "debug",
            ["MCP_SHUTDOWN_TIMEOUT_SECONDS"] = "30",
            ["MCP_RATE_LIMIT_ENABLED"] = "on",
            ["MCP_RATE_LIMIT_PERMIT"] = "100",
            ["MCP_RATE_LIMIT_WINDOW_SECONDS"] = "30",
            ["MCP_HEALTH_READY_CACHE_SECONDS"] = "5",
            ["MCP_CONFIG"] = @"D:\env.json",
        };

        var result = CliEnvParser.Parse([], "MCP", key => environment.GetValueOrDefault(key));

        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
        Assert.Equal("http", result.Settings[S + "Transport"]);
        Assert.Equal("0.0.0.0", result.Settings[S + "Host"]);
        Assert.Equal("3927", result.Settings[S + "Port"]);
        Assert.Equal("env-secret", result.Settings[S + "Auth:Token"]);
        Assert.Equal("true", result.Settings[S + "Auth:AllowUnauthenticated"]);
        Assert.Equal("false", result.Settings[S + "StatelessHttp"]);
        Assert.Equal("Debug", result.Settings[S + "LogLevel"]);
        Assert.Equal("30", result.Settings[S + "ShutdownTimeoutSeconds"]);
        Assert.Equal("true", result.Settings[S + "RateLimiting:Enabled"]);
        Assert.Equal("100", result.Settings[S + "RateLimiting:PermitLimit"]);
        Assert.Equal("30", result.Settings[S + "RateLimiting:WindowSeconds"]);
        Assert.Equal("5", result.Settings[S + "Health:ReadyCacheSeconds"]);
        Assert.Equal(@"D:\env.json", result.ConfigPath);
    }

    [Fact]
    public void InvalidEnvironmentValue_ProducesWarningAndIsIgnored()
    {
        var result = CliEnvParser.Parse(
            [],
            "MCP",
            key => key switch
            {
                "MCP_TRANSPORT" => "carrier-pigeon",
                "MCP_PORT" => "not-a-port",
                "MCP_LOG" => "loud",
                _ => null,
            });

        Assert.Empty(result.Errors);
        Assert.Equal(3, result.Warnings.Count);
        Assert.DoesNotContain(S + "Transport", result.Settings.Keys);
        Assert.DoesNotContain(S + "Port", result.Settings.Keys);
        Assert.DoesNotContain(S + "LogLevel", result.Settings.Keys);
        Assert.All(result.Warnings, warning => Assert.Contains("ignored", warning, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("--transport", "carrier-pigeon")]
    [InlineData("--port", "70000")]
    [InlineData("--port", "2999")]
    [InlineData("--port", "0")]
    [InlineData("--port", "abc")]
    [InlineData("--log", "loud")]
    public void InvalidCliValue_ProducesError(string flag, string value)
    {
        var result = CliEnvParser.Parse([flag, value], "MCP", _ => null);

        Assert.True(result.HasErrors);
        Assert.Single(result.Errors);
    }

    [Theory]
    [InlineData("3000")]
    [InlineData("65535")]
    public void PortRangeBoundaries_AreAccepted(string port)
    {
        var result = CliEnvParser.Parse(["--port", port], "MCP", _ => null);

        Assert.Empty(result.Errors);
        Assert.Equal(port, result.Settings[S + "Port"]);
    }

    [Theory]
    [InlineData("--transport")]
    [InlineData("--port")]
    [InlineData("--auth-token")]
    [InlineData("--config")]
    public void MissingCliValue_ProducesError(string flag)
    {
        var result = CliEnvParser.Parse([flag], "MCP", _ => null);

        Assert.True(result.HasErrors);
        Assert.Contains("requires a value", Assert.Single(result.Errors), StringComparison.Ordinal);
    }

    [Fact]
    public void ValueLookingLikeFlag_IsTreatedAsMissing()
    {
        var result = CliEnvParser.Parse(["--port", "--host", "localhost"], "MCP", _ => null);

        Assert.True(result.HasErrors);
        Assert.Contains("--port requires a value", result.Errors[0], StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownFlags_AreIgnoredAndPositionalsCollected()
    {
        var result = CliEnvParser.Parse(
            ["--unknown-flag", "some-value", "--client-flag=1", "root-path"],
            "MCP",
            _ => null);

        Assert.Empty(result.Errors);
        Assert.Empty(result.Settings);
        Assert.Equal(new[] { "some-value", "root-path" }, result.PositionalArgs);
    }

    [Fact]
    public void ShortFlags_AreRecognized()
    {
        var help = CliEnvParser.Parse(["-h"], "MCP", _ => null);
        var version = CliEnvParser.Parse(["-v"], "MCP", _ => null);

        Assert.True(help.ShowHelp);
        Assert.False(help.ShowVersion);
        Assert.True(version.ShowVersion);
    }

    [Fact]
    public void CustomEnvPrefix_IsUsed()
    {
        var result = CliEnvParser.Parse(
            [],
            "MYSRV",
            key => key switch
            {
                "MYSRV_TRANSPORT" => "http",
                "MCP_TRANSPORT" => "stdio",
                _ => null,
            });

        Assert.Equal("http", result.Settings[S + "Transport"]);
    }

    [Fact]
    public void CliConfigPath_OverridesEnvironment()
    {
        var result = CliEnvParser.Parse(
            ["--config", "cli.json"],
            "MCP",
            key => key == "MCP_CONFIG" ? "env.json" : null);

        Assert.Equal("cli.json", result.ConfigPath);
    }

    [Fact]
    public void SecretValue_NeverAppearsInDiagnostics()
    {
        const string secret = "super-secret-token-value";

        var result = CliEnvParser.Parse(
            ["--auth-token", secret, "--port", "bad"],
            "MCP",
            _ => null);

        Assert.True(result.HasErrors);
        Assert.All(result.Errors, error => Assert.DoesNotContain(secret, error, StringComparison.Ordinal));
        Assert.All(result.Warnings, warning => Assert.DoesNotContain(secret, warning, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("--stateless=false", "false")]
    [InlineData("--stateless", "true")]
    [InlineData("--stateful=false", "true")]
    [InlineData("--stateful", "false")]
    public void SessionModeFlags_MapToStatelessSetting(string argument, string expected)
    {
        var result = CliEnvParser.Parse([argument], "MCP", _ => null);

        Assert.Empty(result.Errors);
        Assert.Equal(expected, result.Settings[S + "StatelessHttp"]);
    }

    [Fact]
    public void HttpAndStdioShortcuts_SetTransport()
    {
        Assert.Equal("http", CliEnvParser.Parse(["--http"], "MCP", _ => null).Settings[S + "Transport"]);
        Assert.Equal("stdio", CliEnvParser.Parse(["--stdio"], "MCP", _ => null).Settings[S + "Transport"]);
    }

    [Theory]
    [InlineData("TRANSPORT", "McpHosting:Transport")]
    [InlineData("AUTH_TOKEN", "McpHosting:Auth:Token")]
    [InlineData("rate_limit_permit", "McpHosting:RateLimiting:PermitLimit")]
    [InlineData("UNKNOWN", null)]
    public void MapEnvironmentKey_ReturnsCanonicalKey(string suffix, string? expected)
    {
        Assert.Equal(expected, CliEnvParser.MapEnvironmentKey(suffix));
    }
}
