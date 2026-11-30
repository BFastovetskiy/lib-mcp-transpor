using McpHosting.Configuration;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace McpHosting;

/// <summary>
/// Transport factory. Lets the core (<c>McpHosting</c>) avoid a dependency on ASP.NET Core:
/// the HTTP factory lives in the <c>McpHosting.Http</c> assembly and is passed to <see cref="McpHost.Create"/>.
/// </summary>
public interface IMcpTransportFactory
{
    /// <summary>Creates a host with the transport selected in the settings.</summary>
    IMcpServerHost Create(McpHostingSetup setup);
}

/// <summary>
/// Abstraction of a running host: DI container, configuration, and MCP builder.
/// Implementations: stdio (core) and HTTP (McpHosting.Http).
/// </summary>
public interface IMcpServerHost
{
    /// <summary>Server dependency injection container.</summary>
    IServiceCollection Services { get; }

    /// <summary>
    /// Final configuration: code defaults → JSON file → env → CLI,
    /// plus consumer sections from the same JSON file.
    /// </summary>
    ConfigurationManager Configuration { get; }

    /// <summary>MCP builder: <c>WithTools…</c>, <c>WithPrompts…</c>.</summary>
    IMcpServerBuilder Mcp { get; }

    /// <summary>Builds and runs the host until completion. Returns the exit code.</summary>
    Task<int> RunAsync(CancellationToken cancellationToken);
}
