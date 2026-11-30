using McpHosting.Http.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace McpHosting.Http.Guard;

/// <summary>
/// Guards the MCP endpoint before it reaches the SDK: exact raw path (percent-encoded variants are rejected),
/// POST only, and an Origin allow-list on a loopback bind (DNS rebinding protection).
/// Does not touch requests to other paths — they are handled by regular routing (404).
/// </summary>
public sealed class McpEndpointGuardMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _endpoint;
    private readonly bool _requirePostOnly;
    private readonly bool _validateOrigin;

    /// <summary>Created via <c>UseMiddleware</c> with parameters from the host options.</summary>
    public McpEndpointGuardMiddleware(
        RequestDelegate next,
        string endpoint,
        bool requirePostOnly,
        bool validateOrigin)
    {
        ArgumentNullException.ThrowIfNull(next);
        ArgumentException.ThrowIfNullOrWhiteSpace(endpoint);

        _next = next;
        _endpoint = endpoint;
        _requirePostOnly = requirePostOnly;
        _validateOrigin = validateOrigin;
    }

    /// <summary>Middleware entry point.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (!IsExactEndpoint(context))
        {
            await _next(context);
            return;
        }
        if (_requirePostOnly && !HttpMethods.IsPost(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            context.Response.Headers.Allow = "POST";
            return;
        }

        if (_validateOrigin && !LoopbackProbe.IsOriginAllowed(context.Request.Headers.Origin.ToString()))
        {
            await WritePlainAsync(context, StatusCodes.Status403Forbidden, "Forbidden");
            return;
        }

        await _next(context);
    }

    /// <summary>
    /// Compares the undecoded <c>RawTarget</c> with the endpoint path: <c>/%6dcp</c> decodes
    /// to <c>/mcp</c> but must not be accepted. The query string is ignored.
    /// Absolute-form request targets are supported too (<c>POST http://host/mcp HTTP/1.1</c>):
    /// the path is extracted from the raw string without decoding.
    /// </summary>
    public static bool MatchesRawTarget(string? rawTarget, string endpoint)
    {
        if (string.IsNullOrEmpty(rawTarget) || string.IsNullOrEmpty(endpoint))
            return false;

        var target = StripAbsoluteForm(rawTarget);
        var queryIndex = target.IndexOf('?', StringComparison.Ordinal);
        var path = queryIndex >= 0 ? target[..queryIndex] : target;

        return path.Equals(endpoint, StringComparison.Ordinal);
    }

    private static string StripAbsoluteForm(string rawTarget)
    {
        if (!rawTarget.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !rawTarget.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return rawTarget;
        }

        var schemeEnd = rawTarget.IndexOf("://", StringComparison.Ordinal);
        var pathStart = rawTarget.IndexOf('/', schemeEnd + 3);

        return pathStart >= 0 ? rawTarget[pathStart..] : "/";
    }

    private bool IsExactEndpoint(HttpContext context) =>
        MatchesRawTarget(context.Features.Get<IHttpRequestFeature>()?.RawTarget, _endpoint);

    private static async Task WritePlainAsync(HttpContext context, int statusCode, string body)
    {
        context.Response.StatusCode = statusCode;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync(body);
    }
}
