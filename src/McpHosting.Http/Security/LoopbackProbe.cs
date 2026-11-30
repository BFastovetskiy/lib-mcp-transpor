using System.Net;

namespace McpHosting.Http.Security;

/// <summary>
/// Classification of the HTTP bind address: loopback or external interface.
/// A single implementation instead of the three different ones (<c>IsLoopbackListenUrl</c>, <c>ResolveHost</c>,
/// <c>IsOriginAllowed</c>) from the existing MCP projects.
/// </summary>
public static class LoopbackProbe
{
    /// <summary>
    /// <c>true</c> only for known local addresses: <c>localhost</c>, <c>127.0.0.0/8</c>, <c>::1</c>.
    /// An unparsable value is considered external (strict default: unknown is unsafe).
    /// </summary>
    public static bool IsLoopbackBind(string? urlOrHost)
    {
        if (string.IsNullOrWhiteSpace(urlOrHost))
            return false;

        var value = urlOrHost.Trim();
        string host;

        if (Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            host = uri.Host;
        }
        else
        {
            host = value;

            // Strip the port from "host:port" and "IPv6:port".
            if (host.StartsWith('['))
            {
                var closing = host.IndexOf(']');
                if (closing > 0)
                    host = host[1..closing];
            }
            else if (host.Count(c => c == ':') == 1)
            {
                var colon = host.IndexOf(':');
                host = host[..colon];
            }
        }

        host = host.Trim().TrimStart('[').TrimEnd(']');

        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        if (host is "*" or "+" or "0.0.0.0" or "::" or "any")
            return false;

        return IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address);
    }

    /// <summary>
    /// Validates the <c>Origin</c> header value for a loopback bind: an empty Origin is allowed,
    /// only <c>localhost</c>, <c>127.0.0.1</c>, and <c>::1</c> are allowed (DNS rebinding protection).
    /// </summary>
    public static bool IsOriginAllowed(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin))
            return true;

        if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri))
            return false;

        var host = uri.Host.TrimStart('[').TrimEnd(']');

        return host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
               || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
    }
}
