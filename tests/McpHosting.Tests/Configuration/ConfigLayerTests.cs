using McpHosting.Configuration;
using Microsoft.Extensions.Logging;

namespace McpHosting.Tests.Configuration;

public sealed class ConfigLayerTests : IDisposable
{
    private readonly TempDirectory _temp = new();

    private static McpHostingOptions Defaults() => new()
    {
        ServerName = "test-server",
        EnvPrefix = "MCP",
        Port = 5000,
    };

    [Fact]
    public void Defaults_AreAppliedWhenNoSourcesProvided()
    {
        var setup = ConfigLayer.Build([], Defaults(), _ => null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(5000, setup.Options.Port);
        Assert.Equal(TransportKind.Stdio, setup.Options.Transport);
        Assert.Equal(LogLevel.Warning, setup.Options.LogLevel);
        Assert.Contains(McpHostingOptions.SectionName + ":Port", setup.Flattened.Keys);
    }

    [Fact]
    public void JsonFile_OverridesDefaults_AndExposesConsumerSections()
    {
        var path = _temp.WriteJson("app.json", """
            {
              "McpHosting": { "Port": 3123, "LogLevel": "Debug" },
              "MyApp": { "Key": "value" }
            }
            """);

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(3123, setup.Options.Port);
        Assert.Equal(LogLevel.Debug, setup.Options.LogLevel);
        Assert.Equal("value", setup.Configuration["MyApp:Key"]);
        Assert.Equal(path, setup.ConfigFilePath);
    }

    [Fact]
    public void Environment_OverridesJson()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Port": 3100 } }""");

        var setup = ConfigLayer.Build(
            ["--config", path],
            Defaults(),
            key => key == "MCP_PORT" ? "3200" : null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(3200, setup.Options.Port);
    }

    [Fact]
    public void Cli_OverridesEnvironmentAndJson()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Port": 3100 } }""");

        var setup = ConfigLayer.Build(
            ["--config", path, "--port", "3300"],
            Defaults(),
            key => key == "MCP_PORT" ? "3200" : null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(3300, setup.Options.Port);
    }

    [Theory]
    [InlineData("http", TransportKind.Http)]
    [InlineData("streamable-http", TransportKind.Http)]
    [InlineData("HTTP-STREAM", TransportKind.Http)]
    [InlineData("stdio", TransportKind.Stdio)]
    public void TransportAliasesInJson_AreNormalized(string value, TransportKind expected)
    {
        var path = _temp.WriteJson("app.json", $$"""{ "McpHosting": { "Transport": "{{value}}" } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(expected, setup.Options.Transport);
    }

    [Fact]
    public void InvalidTransportInJson_IsReportedAsError()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Transport": "carrier-pigeon" } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("carrier-pigeon", StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownKeyInHostingSection_IsReportedAsError()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Portt": 1 } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("McpHosting:Portt", StringComparison.Ordinal));
    }

    [Fact]
    public void UnknownKeysInConsumerSection_AreAllowed()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Port": 3001 }, "Anything": { "Goes": true } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
    }

    [Fact]
    public void MissingExplicitConfigFile_IsError()
    {
        var missing = Path.Combine(_temp.Path, "missing.json");

        var setup = ConfigLayer.Build(["--config", missing], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("not found", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void InvalidJson_IsErrorMentioningPath()
    {
        var path = _temp.WriteJson("broken.json", """{ "McpHosting": { "Port": } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains(path, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void InvalidConfigPath_IsErrorNotException()
    {
        var setup = ConfigLayer.Build(["--config", "bad\0path.json"], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("invalid", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void InvalidAutoDiscoverFileName_IsErrorNotException()
    {
        var defaults = Defaults();
        defaults.AutoDiscoverConfigFile = true;
        defaults.ConfigFileName = "bad\0name.json";

        var setup = ConfigLayer.Build([], defaults, _ => null, contentRoot: _temp.Path);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("invalid", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void GuardOptions_AreBoundFromJson()
    {
        var path = _temp.WriteJson(
            "app.json",
            """{ "McpHosting": { "Guard": { "RequirePostOnly": false, "ValidateOriginOnLoopback": false } } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.False(setup.Options.Guard.RequirePostOnly);
        Assert.False(setup.Options.Guard.ValidateOriginOnLoopback);
    }

    [Fact]
    public void AutoDiscovery_IsDisabledByDefault()
    {
        _temp.WriteJson("mcp.config.json", """{ "McpHosting": { "Port": 7777 } }""");

        var setup = ConfigLayer.Build([], Defaults(), _ => null, contentRoot: _temp.Path);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(5000, setup.Options.Port);
        Assert.Null(setup.ConfigFilePath);
    }

    [Fact]
    public void AutoDiscovery_LoadsFileNextToAssembly_WhenEnabled()
    {
        _temp.WriteJson("mcp.config.json", """{ "McpHosting": { "Port": 7777 } }""");
        var defaults = Defaults();
        defaults.AutoDiscoverConfigFile = true;

        var setup = ConfigLayer.Build([], defaults, _ => null, contentRoot: _temp.Path);

        Assert.False(setup.HasErrors, string.Join(Environment.NewLine, setup.Errors));
        Assert.Equal(7777, setup.Options.Port);
        Assert.NotNull(setup.ConfigFilePath);
    }

    [Fact]
    public void TokenFromFile_ProducesWarning_TokenFromEnvironmentDoesNot()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Auth": { "Token": "file-secret" } } }""");

        var fromFile = ConfigLayer.Build(["--config", path], Defaults(), _ => null);
        Assert.True(fromFile.Options.Auth.IsEnabled);
        Assert.Contains(fromFile.Warnings, warning => warning.Contains("AUTH_TOKEN", StringComparison.Ordinal));

        var fromEnvironment = ConfigLayer.Build(
            ["--config", path],
            Defaults(),
            key => key == "MCP_AUTH_TOKEN" ? "env-secret" : null);

        Assert.Equal("env-secret", fromEnvironment.Options.Auth.Token);
        Assert.DoesNotContain(fromEnvironment.Warnings, warning => warning.Contains("read from the config file", StringComparison.Ordinal));
    }

    [Fact]
    public void HelpAndVersion_SkipConfigLoading()
    {
        var help = ConfigLayer.Build(["--help", "--config", Path.Combine(_temp.Path, "missing.json")], Defaults(), _ => null);
        var version = ConfigLayer.Build(["--version"], Defaults(), _ => null);

        Assert.True(help.Parse.ShowHelp);
        Assert.False(help.HasErrors);

        Assert.True(version.Parse.ShowVersion);
        Assert.False(version.HasErrors);
    }

    [Fact]
    public void Help_ReflectsCliOverrides()
    {
        var setup = ConfigLayer.Build(
            ["--help", "--port", "9000", "--transport", "http"],
            Defaults(),
            _ => null);

        Assert.True(setup.Parse.ShowHelp);
        Assert.Equal(9000, setup.Options.Port);
        Assert.Equal(TransportKind.Http, setup.Options.Transport);
        Assert.False(setup.HasErrors);
    }

    [Fact]
    public void InvalidValueForTypedOption_IsReportedAsError()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Port": "not-a-number" } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("Invalid configuration value", StringComparison.Ordinal));
    }

    [Fact]
    public void OptionsValidationErrors_AreReported()
    {
        var path = _temp.WriteJson("app.json", """{ "McpHosting": { "Port": 0 } }""");

        var setup = ConfigLayer.Build(["--config", path], Defaults(), _ => null);

        Assert.True(setup.HasErrors);
        Assert.Contains(setup.Errors, error => error.Contains("Port", StringComparison.Ordinal));
    }

    public void Dispose() => _temp.Dispose();

    private sealed class TempDirectory : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "mcp-hosting-tests",
            Guid.NewGuid().ToString("N"));

        public TempDirectory() => Directory.CreateDirectory(Path);

        public string WriteJson(string name, string content)
        {
            var fullPath = System.IO.Path.Combine(Path, name);
            File.WriteAllText(fullPath, content);
            return fullPath;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // Temporary directory: if a file is still in use, the OS will clean it up later.
            }
        }
    }
}
