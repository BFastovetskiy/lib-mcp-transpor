namespace McpHosting.Configuration;

/// <summary>
/// Health endpoints of the HTTP mode: <c>/health</c>, <c>/health/live</c>, <c>/health/ready</c>.
/// They are not part of the MCP protocol and are excluded from authentication by default.
/// </summary>
public sealed class HealthOptions
{
    /// <summary>Publish the health endpoints.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Base path of the health endpoints.</summary>
    public string Path { get; set; } = "/health";

    /// <summary>Readiness check result cache, seconds (0 — no cache).</summary>
    public int ReadyCacheSeconds { get; set; } = 15;

    /// <summary>Validates the health endpoint settings.</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();

        if (!Enabled)
            return errors;

        if (!Path.StartsWith('/'))
        {
            errors.Add(
                $"{McpHostingOptions.SectionName}:Health:{nameof(Path)} must start with '/', got '{Path}'.");
        }

        if (Path.Length > 1 && Path.EndsWith('/'))
        {
            errors.Add(
                $"{McpHostingOptions.SectionName}:Health:{nameof(Path)} must not end with '/', got '{Path}'.");
        }

        if (ReadyCacheSeconds < 0)
        {
            errors.Add(
                $"{McpHostingOptions.SectionName}:Health:{nameof(ReadyCacheSeconds)} must be >= 0, got {ReadyCacheSeconds}.");
        }

        return errors;
    }
}
