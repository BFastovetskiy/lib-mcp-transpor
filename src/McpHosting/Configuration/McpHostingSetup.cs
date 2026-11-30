using Microsoft.Extensions.Configuration;

namespace McpHosting.Configuration;

/// <summary>
/// Result of building the configuration: final options, IConfiguration, parsed arguments,
/// and diagnostics. Created by <see cref="ConfigLayer.Build"/>; used by the host.
/// </summary>
public sealed record McpHostingSetup
{
    /// <summary>Final options after all sources are applied.</summary>
    public required McpHostingOptions Options { get; init; }

    /// <summary>Full configuration (including consumer sections from the JSON file).</summary>
    public required IConfiguration Configuration { get; init; }

    /// <summary>Flat representation of the configuration — fed into the host IConfiguration.</summary>
    public required IReadOnlyDictionary<string, string?> Flattened { get; init; }

    /// <summary>CLI/env parse result.</summary>
    public required CliParseResult Parse { get; init; }

    /// <summary>Path of the JSON file actually loaded; <c>null</c> — no file.</summary>
    public string? ConfigFilePath { get; init; }

    /// <summary>Fatal configuration errors.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Non-critical warnings (invalid env, token in the file, etc.).</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary><c>true</c> when the configuration is not usable for startup.</summary>
    public bool HasErrors => Errors.Count > 0;
}
