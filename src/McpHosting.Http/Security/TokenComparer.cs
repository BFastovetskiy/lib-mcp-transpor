using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Primitives;

namespace McpHosting.Http.Security;

/// <summary>
/// Access token extraction and comparison. Comparison is performed over SHA-256 via
/// <see cref="CryptographicOperations.FixedTimeEquals(ReadOnlySpan{byte}, ReadOnlySpan{byte})"/>:
/// the time does not depend on the length or on the position of the first difference.
/// </summary>
public static class TokenComparer
{
    /// <summary>Compares the presented token with the expected one without timing leakage.</summary>
    public static bool FixedTimeEquals(string? provided, string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);

        if (string.IsNullOrEmpty(provided))
            return false;

        return CryptographicOperations.FixedTimeEquals(
            SHA256.HashData(Encoding.UTF8.GetBytes(provided)),
            SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
    }

    /// <summary>
    /// Extracts the token from the request: <c>X-Api-Key</c> (if allowed) or <c>Authorization: Bearer</c>.
    /// Returns <c>null</c> if there is no token.
    /// </summary>
    public static string? Extract(HttpRequest request, bool acceptApiKeyHeader)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (acceptApiKeyHeader &&
            request.Headers.TryGetValue("X-Api-Key", out var apiKey) &&
            !StringValues.IsNullOrEmpty(apiKey))
        {
            var value = apiKey.ToString().Trim();
            if (value.Length > 0)
                return value;
        }

        return ExtractBearer(request.Headers.Authorization.ToString());
    }

    /// <summary>Extracts the token from the <c>Authorization</c> header value.</summary>
    public static string? ExtractBearer(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
            return null;

        const string prefix = "Bearer ";
        if (!authorizationHeader.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var value = authorizationHeader[prefix.Length..].Trim();
        return value.Length == 0 ? null : value;
    }
}
