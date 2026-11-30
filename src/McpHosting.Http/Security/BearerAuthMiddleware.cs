using McpHosting.Configuration;
using Microsoft.AspNetCore.Http;

namespace McpHosting.Http.Security;

/// <summary>
/// Validates <c>Authorization: Bearer</c>/<c>X-Api-Key</c> on every request,
/// except paths from <see cref="AuthOptions.ExcludedPaths"/> (health, etc.).
/// Enabled only when a token is configured.
/// </summary>
public sealed class BearerAuthMiddleware
{
    private readonly RequestDelegate _next;
    private readonly AuthOptions _options;
    private readonly PathString[] _excludedPaths;

    /// <summary>Created via <c>UseMiddleware</c> with the host options.</summary>
    public BearerAuthMiddleware(RequestDelegate next, McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentNullException.ThrowIfNull(options);

        _next = next;
        _options = options.Auth;
        _excludedPaths = options.Auth.ExcludedPaths
            .Where(path => path.Length > 0)
            .Select(path => new PathString(path))
            .ToArray();
    }

    /// <summary>Middleware entry point.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (IsExcluded(context.Request.Path))
        {
            await _next(context);
            return;
        }

        var provided = TokenComparer.Extract(context.Request, _options.AcceptApiKeyHeader);
        if (!TokenComparer.FixedTimeEquals(provided, _options.Token!))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            context.Response.Headers.WWWAuthenticate = "Bearer";
            await context.Response.WriteAsync("Unauthorized");
            return;
        }

        await _next(context);
    }

    private bool IsExcluded(PathString path) =>
        _excludedPaths.Any(excluded => path.StartsWithSegments(excluded, StringComparison.OrdinalIgnoreCase));
}
