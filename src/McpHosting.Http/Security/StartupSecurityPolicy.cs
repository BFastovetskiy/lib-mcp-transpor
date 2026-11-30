using McpHosting.Configuration;

namespace McpHosting.Http.Security;

/// <summary>
/// Startup policy for the HTTP surface: an unsafe bind without a token is forbidden
/// unless the consumer explicitly allowed it via <c>--allow-unauthenticated</c>.
/// </summary>
public static class StartupSecurityPolicy
{
    /// <summary>
    /// Returns fatal configuration errors. A non-empty list means the host must refuse to start.
    /// </summary>
    public static IReadOnlyList<string> Validate(McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        if (options.Auth.IsEnabled || options.Auth.AllowUnauthenticated)
            return errors;

        if (options.Auth.RejectNonLoopbackWithoutToken &&
            !LoopbackProbe.IsLoopbackBind(options.EffectiveListenUrl))
        {
            errors.Add(
                $"Refusing to expose an unauthenticated MCP endpoint on non-loopback address " +
                $"'{options.EffectiveListenUrl}'.");
            errors.Add(
                "Use --auth-token <token> (or the auth token environment variable) and send " +
                "'Authorization: Bearer <token>', or pass --allow-unauthenticated explicitly for a trusted network.");
            errors.Add(
                "Recommended: bind to 127.0.0.1 and reach it through an SSH tunnel or an authenticated reverse proxy.");
        }

        return errors;
    }

    /// <summary>
    /// Non-critical warnings: an unsafe configuration that was explicitly allowed.
    /// </summary>
    public static IReadOnlyList<string> Warnings(McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var warnings = new List<string>();

        if (!options.Auth.IsEnabled &&
            options.Auth.AllowUnauthenticated &&
            !LoopbackProbe.IsLoopbackBind(options.EffectiveListenUrl))
        {
            warnings.Add(
                $"HTTP endpoint is bound to non-loopback address '{options.EffectiveListenUrl}' " +
                "WITHOUT authentication (--allow-unauthenticated).");
        }

        if (options.Auth.IsEnabled && !LoopbackProbe.IsLoopbackBind(options.EffectiveListenUrl))
        {
            warnings.Add(
                $"HTTP endpoint is bound to non-loopback address '{options.EffectiveListenUrl}'; " +
                "bearer-token authentication is enabled.");

            if (options.EffectiveListenUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
            {
                warnings.Add(
                    "Bearer token will be transmitted over plain HTTP; terminate TLS in front of the server " +
                    "or use an SSH tunnel/reverse proxy.");
            }
        }

        return warnings;
    }
}
