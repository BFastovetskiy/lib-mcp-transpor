using System.Reflection;
using McpHosting.Configuration;
using ModelContextProtocol.Protocol;

namespace McpHosting.Identity;

/// <summary>
/// Server identity for the MCP handshake: name, title, and version.
/// The version comes from the options, otherwise from the entry assembly attributes.
/// </summary>
public static class ServerIdentity
{
    /// <summary>Creates the <see cref="Implementation"/> for the <c>initialize</c> response.</summary>
    public static Implementation Create(McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return new Implementation
        {
            Name = options.ServerName,
            Title = string.IsNullOrWhiteSpace(options.ServerTitle) ? options.ServerName : options.ServerTitle,
            Version = ResolveVersion(options),
        };
    }

    /// <summary>
    /// Server version: <see cref="McpHostingOptions.ServerVersion"/>, otherwise
    /// <see cref="AssemblyInformationalVersionAttribute"/> of the entry assembly (without the <c>+commit</c> suffix),
    /// otherwise the assembly version, otherwise <c>1.0.0</c>.
    /// </summary>
    public static string ResolveVersion(McpHostingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (!string.IsNullOrWhiteSpace(options.ServerVersion))
            return options.ServerVersion.Trim();

        var assembly = Assembly.GetEntryAssembly() ?? typeof(ServerIdentity).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = !string.IsNullOrWhiteSpace(informational)
            ? informational
            : assembly.GetName().Version?.ToString(3);

        return (version ?? "1.0.0").Split('+')[0];
    }
}
