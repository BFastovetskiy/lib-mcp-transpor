namespace McpHosting.Configuration;

/// <summary>
/// HTTP authentication settings for the MCP endpoint. Defaults are strict: the token is accepted
/// only when present, an unsafe bind without a token is rejected, and Origin is validated.
/// </summary>
public sealed class AuthOptions
{
    /// <summary>
    /// Shared secret. <c>null</c>/empty string — authentication is disabled.
    /// The recommended source is the <c>&lt;PREFIX&gt;_AUTH_TOKEN</c> environment variable, not a JSON file.
    /// </summary>
    public string? Token { get; set; }

    /// <summary>Also accept the token in the <c>X-Api-Key</c> header (compatibility with taiga-mcp).</summary>
    public bool AcceptApiKeyHeader { get; set; } = true;

    /// <summary>
    /// Refuse to start when HTTP is bound to a non-loopback address without a token.
    /// This guard can be disabled only together with an explicit <see cref="AllowUnauthenticated"/>.
    /// </summary>
    public bool RejectNonLoopbackWithoutToken { get; set; } = true;

    /// <summary>Explicit permission for an unsafe bind without a token (--allow-unauthenticated).</summary>
    public bool AllowUnauthenticated { get; set; }

    /// <summary>Paths excluded from authentication (health, etc.).</summary>
    public string[] ExcludedPaths { get; set; } = ["/health", "/health/live", "/health/ready"];

    /// <summary><c>true</c> when a token is set and authentication is enabled.</summary>
    public bool IsEnabled => !string.IsNullOrWhiteSpace(Token);

    /// <summary>Validates the authentication settings.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (Token is not null && Token.Length > 0 && string.IsNullOrWhiteSpace(Token))
            errors.Add($"{McpHostingOptions.SectionName}:Auth:{nameof(Token)} must not consist of whitespace only.");

        foreach (var path in ExcludedPaths)
        {
            if (path == "/")
            {
                errors.Add(
                    $"{McpHostingOptions.SectionName}:Auth:{nameof(ExcludedPaths)} must not contain the root path '/': " +
                    "it would disable authentication for the whole server.");
                continue;
            }

            if (!path.StartsWith('/'))
            {
                errors.Add(
                    $"{McpHostingOptions.SectionName}:Auth:{nameof(ExcludedPaths)} entry '{path}' must start with '/'.");
            }
        }

        // AllowUnauthenticated + Token do not conflict: the flag only permits a non-loopback bind,
        // while a configured token is still validated by the middleware. This is not an error.

        return errors;
    }
}
