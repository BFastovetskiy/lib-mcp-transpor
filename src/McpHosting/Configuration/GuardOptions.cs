namespace McpHosting.Configuration;

/// <summary>
/// Guard for the HTTP surface of the MCP endpoint. This is not authentication: the guard constrains
/// the request shape (method, Origin), while the token is validated by <see cref="AuthOptions"/>.
/// </summary>
public sealed class GuardOptions
{
    /// <summary>Allow only POST requests to the MCP endpoint.</summary>
    public bool RequirePostOnly { get; set; } = true;

    /// <summary>
    /// Validate the <c>Origin</c> header on a loopback bind: only
    /// <c>localhost</c>/<c>127.0.0.1</c>/<c>::1</c> are allowed (protection against DNS rebinding).
    /// </summary>
    public bool ValidateOriginOnLoopback { get; set; } = true;
}
