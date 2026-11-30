namespace McpHosting.Configuration;

/// <summary>
/// Schema of the <c>McpHosting</c> section: the set of allowed keys. An unknown key is a startup error
/// rather than a silent ignore: a typo in the config must be visible immediately.
/// </summary>
public static class ConfigurationSchema
{
    private static readonly HashSet<string> KnownKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "ServerName",
        "ServerTitle",
        "ServerVersion",
        "ServerInstructions",
        "EnvPrefix",
        "Transport",
        "Host",
        "Port",
        "Urls",
        "McpPath",
        "StatelessHttp",
        "LogLevel",
        "ShutdownTimeoutSeconds",
        "AutoDiscoverConfigFile",
        "ConfigFileName",
        "Auth:Token",
        "Auth:AcceptApiKeyHeader",
        "Auth:RejectNonLoopbackWithoutToken",
        "Auth:AllowUnauthenticated",
        "Auth:ExcludedPaths",
        "Guard:RequirePostOnly",
        "Guard:ValidateOriginOnLoopback",
        "RateLimiting:Enabled",
        "RateLimiting:PermitLimit",
        "RateLimiting:WindowSeconds",
        "RateLimiting:QueueLimit",
        "RateLimiting:ExcludedPaths",
        "Health:Enabled",
        "Health:Path",
        "Health:ReadyCacheSeconds",
    };

    private static readonly string[] ArrayPrefixes = ["Auth:ExcludedPaths:", "RateLimiting:ExcludedPaths:"];

    /// <summary>
    /// Returns the absolute keys of the <c>McpHosting</c> section that are missing from the schema.
    /// Keys from other sections are ignored — they belong to the consumer.
    /// </summary>
    public static IReadOnlyList<string> FindUnknownKeys(IEnumerable<string> absoluteKeys)
    {
        ArgumentNullException.ThrowIfNull(absoluteKeys);

        var sectionPrefix = McpHostingOptions.SectionName + ":";
        var unknown = new List<string>();

        foreach (var key in absoluteKeys)
        {
            if (!key.StartsWith(sectionPrefix, StringComparison.OrdinalIgnoreCase))
                continue;

            var relative = key[sectionPrefix.Length..];
            if (KnownKeys.Contains(relative))
                continue;

            if (ArrayPrefixes.Any(prefix => relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                continue;

            unknown.Add(key);
        }

        return unknown;
    }
}
