namespace McpHosting.Configuration;

/// <summary>
/// Rate limiting for the MCP endpoint (fixed window, partitioned by token or IP).
/// Disabled by default: the strict defaults concern authentication, not limits.
/// </summary>
public sealed class RateLimitOptions
{
    /// <summary>Enable rate limiting.</summary>
    public bool Enabled { get; set; }

    /// <summary>Number of requests allowed per window per partition.</summary>
    public int PermitLimit { get; set; } = 50;

    /// <summary>Window length in seconds.</summary>
    public int WindowSeconds { get; set; } = 60;

    /// <summary>Wait queue size when the limit is exhausted (0 — respond 429 immediately).</summary>
    public int QueueLimit { get; set; }

    /// <summary>
    /// Additional paths exempt from rate limiting (for example, <c>/metrics</c>).
    /// Health paths are excluded automatically.
    /// </summary>
    public string[] ExcludedPaths { get; set; } = [];

    /// <summary>Validates the rate limiter settings.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        foreach (var path in ExcludedPaths)
        {
            if (path == "/")
            {
                errors.Add(
                    $"{McpHostingOptions.SectionName}:RateLimiting:{nameof(ExcludedPaths)} must not contain the root path '/': " +
                    "it would disable rate limiting for the whole server.");
                continue;
            }

            if (!path.StartsWith('/'))
            {
                errors.Add(
                    $"{McpHostingOptions.SectionName}:RateLimiting:{nameof(ExcludedPaths)} entry '{path}' must start with '/'.");
            }
        }

        if (!Enabled)
            return errors;

        if (PermitLimit < 1)
        {
            errors.Add(
                $"{McpHostingOptions.SectionName}:RateLimiting:{nameof(PermitLimit)} must be >= 1 when enabled, got {PermitLimit}.");
        }

        if (WindowSeconds < 1)
        {
            errors.Add(
                $"{McpHostingOptions.SectionName}:RateLimiting:{nameof(WindowSeconds)} must be >= 1 when enabled, got {WindowSeconds}.");
        }

        if (QueueLimit < 0)
        {
            errors.Add(
                $"{McpHostingOptions.SectionName}:RateLimiting:{nameof(QueueLimit)} must be >= 0, got {QueueLimit}.");
        }

        return errors;
    }
}
