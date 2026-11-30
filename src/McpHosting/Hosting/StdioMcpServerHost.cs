using System.Text;
using McpHosting.Configuration;
using McpHosting.Identity;
using McpHosting.Logging;
using McpHosting.Observability;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ModelContextProtocol.Server;

namespace McpHosting.Hosting;

/// <summary>
/// stdio host: <see cref="HostApplicationBuilder"/> without ASP.NET Core.
/// stdout is reserved for JSON-RPC, and all logs are forced to stderr.
/// </summary>
internal sealed class StdioMcpServerHost : IMcpServerHost
{
    private readonly HostApplicationBuilder _builder;
    private readonly IMcpServerBuilder _mcp;

    public StdioMcpServerHost(McpHostingSetup setup)
    {
        ArgumentNullException.ThrowIfNull(setup);

        _builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            // Arguments are already parsed by the library: the host must not parse them again.
            Args = Array.Empty<string>(),
            // MCP clients start the server from an arbitrary cwd — look for the config next to the assembly.
            ContentRootPath = AppContext.BaseDirectory,
        });

        StderrLogging.Configure(_builder.Logging, setup.Options.LogLevel);
        _builder.Configuration.AddInMemoryCollection(setup.Flattened);
        _builder.Services.Configure<HostOptions>(host =>
            host.ShutdownTimeout = TimeSpan.FromSeconds(setup.Options.ShutdownTimeoutSeconds));

        _mcp = _builder.Services
            .AddMcpServer(options =>
            {
                options.ServerInfo = ServerIdentity.Create(setup.Options);
                options.ServerInstructions = setup.Options.ServerInstructions;
            })
            .WithStdioServerTransport()
            .WithToolCallObservers();
    }

    public IServiceCollection Services => _builder.Services;

    public ConfigurationManager Configuration => _builder.Configuration;

    public IMcpServerBuilder Mcp => _mcp;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        // The encoding cannot always be set: for redirected stdin/stdout this throws IOException.
        try
        {
            Console.InputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // The stream is redirected — keep the system encoding.
        }

        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch (IOException)
        {
            // The stream is redirected — keep the system encoding.
        }

        using var app = _builder.Build();
        await app.RunAsync(cancellationToken);
        return 0;
    }
}
