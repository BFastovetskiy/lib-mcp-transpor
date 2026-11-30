using System.Reflection;
using McpHosting.Configuration;
using McpHosting.Hosting;
using McpHosting.Identity;
using McpHosting.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace McpHosting;

/// <summary>
/// MCP application builder: DI, configuration, MCP tools, and startup.
/// The transport is selected from the settings: stdio is served by the core, HTTP by the factory from
/// <c>McpHosting.Http</c> (passed to <see cref="McpHost.Create"/>).
/// </summary>
public sealed class McpApplicationBuilder
{
    private readonly McpHostingSetup _setup;
    private readonly IMcpTransportFactory? _httpTransportFactory;
    private IMcpServerHost? _host;

    internal McpApplicationBuilder(McpHostingSetup setup, IMcpTransportFactory? httpTransportFactory)
    {
        _setup = setup;
        _httpTransportFactory = httpTransportFactory;
    }

    /// <summary>Server dependency injection container. Registrations are available before <see cref="RunAsync"/>.</summary>
    public IServiceCollection Services => ServerHost.Services;

    /// <summary>Final configuration (including consumer sections from the JSON file).</summary>
    public ConfigurationManager Configuration => ServerHost.Configuration;

    /// <summary>MCP builder for registering tools and prompts.</summary>
    public IMcpServerBuilder Mcp => ServerHost.Mcp;

    /// <summary>Selected transport.</summary>
    public TransportKind Transport => _setup.Options.Transport;

    /// <summary><c>true</c> when the HTTP transport is selected.</summary>
    public bool IsHttpTransport => Transport == TransportKind.Http;

    /// <summary>Final options after CLI/env/JSON are applied.</summary>
    public McpHostingOptions Options => _setup.Options;

    /// <summary>
    /// Registers all tools from the specified assembly. Defaults to the application entry assembly:
    /// without an explicit argument, the SDK would determine the assembly from the calling code, that is, the library itself.
    /// </summary>
    public McpApplicationBuilder WithToolsFromAssembly(Assembly? assembly = null)
    {
        Mcp.WithToolsFromAssembly(assembly ?? EntryAssembly());
        return this;
    }

    /// <summary>
    /// Registers all prompts from the specified assembly. Defaults to the application entry assembly
    /// (see the note on <see cref="WithToolsFromAssembly"/>).
    /// </summary>
    public McpApplicationBuilder WithPromptsFromAssembly(Assembly? assembly = null)
    {
        Mcp.WithPromptsFromAssembly(assembly ?? EntryAssembly());
        return this;
    }

    /// <summary>
    /// Supplements or overrides <see cref="McpServerOptions"/> after the library configuration.
    /// The library sets <c>ServerInfo</c> and <c>ServerInstructions</c>; this method can add
    /// capabilities, pin the ProtocolVersion, change timeouts, and so on.
    /// </summary>
    /// <remarks>
    /// The consumer configuration is registered after the library one, so it runs later
    /// and can override its values. Call before <see cref="RunAsync"/>.
    /// </remarks>
    public McpApplicationBuilder ConfigureMcpServer(Action<McpServerOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);

        Services.Configure(configure);
        return this;
    }

    private static Assembly EntryAssembly() =>
        Assembly.GetEntryAssembly() ?? typeof(McpApplicationBuilder).Assembly;

    /// <summary>
    /// Handles <c>--help</c>/<c>--version</c>, prints configuration diagnostics,
    /// and runs the server until completion. Returns the process exit code.
    /// </summary>
    public async Task<int> RunAsync(CancellationToken cancellationToken = default)
    {
        var options = _setup.Options;

        if (_setup.Parse.ShowHelp)
        {
            Console.Out.Write(UsageText.Build(options));
            return 0;
        }

        if (_setup.Parse.ShowVersion)
        {
            Console.Out.WriteLine($"{options.ServerName} {ServerIdentity.ResolveVersion(options)}");
            return 0;
        }

        foreach (var warning in _setup.Warnings)
            Console.Error.WriteLine($"{options.ServerName}: warning: {warning}");

        if (_setup.HasErrors)
        {
            foreach (var error in _setup.Errors)
                Console.Error.WriteLine($"{options.ServerName}: error: {error}");

            Console.Error.WriteLine();
            Console.Error.Write(UsageText.Build(options));
            return 2;
        }

        if (IsHttpTransport && _httpTransportFactory is null)
        {
            Console.Error.WriteLine($"{options.ServerName}: error: HTTP transport requested, but no transport factory was supplied.");
            Console.Error.WriteLine("  Reference the McpHosting.Http package and pass new HttpTransportFactory() to McpHost.Create.");
            return 3;
        }

        return await ServerHost.RunAsync(cancellationToken);
    }

    private IMcpServerHost ServerHost => _host ??= CreateHost();

    /// <summary>Access for HTTP extensions from the McpHosting.Http assembly.</summary>
    internal IMcpServerHost HostInternal => ServerHost;

    private IMcpServerHost CreateHost()
    {
        if (!IsHttpTransport)
            return new StdioMcpServerHost(_setup);

        if (_httpTransportFactory is null)
        {
            throw new InvalidOperationException(
                "HTTP transport requested, but no transport factory was supplied. " +
                "Reference the McpHosting.Http package and pass new HttpTransportFactory() to McpHost.Create.");
        }

        return _httpTransportFactory.Create(_setup);
    }
}
