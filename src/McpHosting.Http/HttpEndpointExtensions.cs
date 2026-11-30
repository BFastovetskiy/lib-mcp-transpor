using Microsoft.AspNetCore.Http;

namespace McpHosting.Http;

/// <summary>
/// HTTP-specific extensions of <see cref="McpApplicationBuilder"/>. They live in this assembly
/// so that the core does not depend on ASP.NET Core.
/// </summary>
public static class HttpEndpointExtensions
{
    /// <summary>
    /// Registers an additional GET endpoint (for example, <c>/metrics</c>).
    /// Available only with the HTTP transport.
    /// </summary>
    /// <exception cref="InvalidOperationException">The stdio transport is selected.</exception>
    public static McpApplicationBuilder MapHttpGet(
        this McpApplicationBuilder builder,
        string path,
        RequestDelegate handler)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(handler);

        if (builder.HostInternal is not HttpMcpServerHost host)
        {
            throw new InvalidOperationException(
                "MapHttpGet is only available with the HTTP transport. " +
                "Check IsHttpTransport before registering HTTP-only endpoints.");
        }

        host.MapGet(path, handler);
        return builder;
    }
}
