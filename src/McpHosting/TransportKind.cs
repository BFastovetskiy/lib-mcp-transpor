using System.ComponentModel;
using System.Globalization;

namespace McpHosting;

/// <summary>MCP server transport.</summary>
[TypeConverter(typeof(TransportKindConverter))]
public enum TransportKind
{
    /// <summary>stdio: stdin/stdout are occupied by JSON-RPC, so all logs must go to stderr.</summary>
    Stdio = 0,

    /// <summary>Streamable HTTP on top of ASP.NET Core (Kestrel).</summary>
    Http = 1,
}

/// <summary>
/// Canonical transport names and parsing of values from CLI/env/JSON.
/// Historical aliases from existing MCP projects are accepted: <c>streamable-http</c>, <c>http-stream</c>.
/// </summary>
public static class TransportNames
{
    /// <summary>CLI name of the stdio transport.</summary>
    public const string Stdio = "stdio";

    /// <summary>CLI name of the HTTP transport.</summary>
    public const string Http = "http";

    /// <summary>
    /// Parses a transport value case-insensitively, ignoring leading and trailing whitespace.
    /// Returns <c>false</c> for unknown values without throwing.
    /// </summary>
    public static bool TryParse(string? value, out TransportKind transport)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Stdio:
                transport = TransportKind.Stdio;
                return true;
            case Http:
            case "streamable-http":
            case "http-stream":
                transport = TransportKind.Http;
                return true;
            default:
                transport = TransportKind.Stdio;
                return false;
        }
    }

    /// <summary>Returns the canonical CLI transport name.</summary>
    public static string ToCliName(TransportKind transport) =>
        transport == TransportKind.Http ? Http : Stdio;
}

/// <summary>
/// Converter for ConfigurationBinder: allows both canonical names (<c>stdio</c>/<c>http</c>)
/// and aliases (<c>streamable-http</c>) in JSON.
/// </summary>
public sealed class TransportKindConverter : TypeConverter
{
    /// <inheritdoc />
    public override bool CanConvertFrom(ITypeDescriptorContext? context, Type sourceType) =>
        sourceType == typeof(string) || base.CanConvertFrom(context, sourceType);

    /// <inheritdoc />
    public override bool CanConvertTo(ITypeDescriptorContext? context, Type? destinationType) =>
        destinationType == typeof(string) || base.CanConvertTo(context, destinationType);

    /// <inheritdoc />
    public override object? ConvertFrom(
        ITypeDescriptorContext? context,
        CultureInfo? culture,
        object value)
    {
        if (value is string text)
        {
            if (TransportNames.TryParse(text, out var transport))
                return transport;

            throw new FormatException(
                $"Invalid transport value '{text}'. Expected '{TransportNames.Stdio}' or '{TransportNames.Http}' " +
                $"(aliases: streamable-http, http-stream).");
        }

        return base.ConvertFrom(context, culture, value);
    }

    /// <inheritdoc />
    public override object? ConvertTo(
        ITypeDescriptorContext? context,
        CultureInfo? culture,
        object? value,
        Type destinationType)
    {
        if (destinationType == typeof(string) && value is TransportKind transport)
            return TransportNames.ToCliName(transport);

        return base.ConvertTo(context, culture, value, destinationType);
    }
}
