using McpHosting.Configuration;

namespace McpHosting;

/// <summary>
/// Entry point of an MCP server built on the library. Minimal <c>Program.cs</c>:
/// <code>
/// var host = McpHost.Create(args, new McpHostingOptions { ServerName = "my-server" });
/// host.WithToolsFromAssembly();
/// return await host.RunAsync();
/// </code>
/// </summary>
public static class McpHost
{
    /// <summary>
    /// Parses CLI/env/JSON, binds <see cref="McpHostingOptions"/>, and creates the application builder.
    /// </summary>
    /// <param name="args">Process command-line arguments.</param>
    /// <param name="options">Defaults and host settings (server name, env prefix, default port).</param>
    /// <param name="httpTransportFactory">
    /// HTTP transport factory from <c>McpHosting.Http</c>; <c>null</c> — the server supports stdio only.
    /// </param>
    public static McpApplicationBuilder Create(
        string[] args,
        McpHostingOptions options,
        IMcpTransportFactory? httpTransportFactory = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(options);

        var setup = ConfigLayer.Build(args, options);

        // A configuration error is not a reason to throw: RunAsync returns code 2 and prints the help.
        // A forgotten factory with HTTP explicitly selected, however, is a programmer error — fail immediately and clearly.
        if (setup.Options.Transport == TransportKind.Http &&
            httpTransportFactory is null &&
            !setup.Parse.ShowHelp &&
            !setup.Parse.ShowVersion &&
            !setup.HasErrors)
        {
            throw new InvalidOperationException(
                "HTTP transport requested, but no transport factory was supplied. " +
                "Reference the McpHosting.Http package and pass new HttpTransportFactory() to McpHost.Create.");
        }

        return new McpApplicationBuilder(setup, httpTransportFactory);
    }
}
