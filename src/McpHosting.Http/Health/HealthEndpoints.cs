using McpHosting.Configuration;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace McpHosting.Http.Health;

/// <summary>
/// HTTP mode health endpoints: base (<c>/health</c>), liveness (<c>/health/live</c>)
/// and readiness (<c>/health/ready</c>) with a cache. They are not part of the MCP protocol.
/// </summary>
public static class HealthEndpoints
{
    /// <summary>Registers the endpoints if health is enabled in the configuration.</summary>
    public static void MapHealthEndpoints(this WebApplication app, HealthOptions options, string serverName)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(options);

        if (!options.Enabled)
            return;

        var basePath = options.Path;

        app.MapGet(basePath, () => Results.Json(new { status = "ok", server = serverName }));

        app.MapGet($"{basePath}/live", () => Results.Json(new { status = "live", server = serverName }));

        app.MapGet(
            $"{basePath}/ready",
            async (ReadinessProbe probe, CancellationToken cancellationToken) =>
            {
                var result = await probe.CheckAsync(cancellationToken);

                return Results.Json(
                    new
                    {
                        status = result.IsReady ? "ready" : "not_ready",
                        server = serverName,
                        detail = result.Description,
                    },
                    statusCode: result.IsReady ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
            });
    }
}
