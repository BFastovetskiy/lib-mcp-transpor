using System.Net;
using System.Net.Http.Headers;
using System.Text;

namespace McpHosting.Tests.Integration;

/// <summary>Minimal HTTP client for MCP Streamable HTTP in tests (JSON and SSE responses).</summary>
internal static class McpTestHttp
{
    public static async Task<HttpResult> PostAsync(
        HttpClient client,
        string json,
        string? bearer = null,
        string? apiKey = null,
        string? origin = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/mcp")
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));

        if (bearer is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

        if (apiKey is not null)
            request.Headers.Add("X-Api-Key", apiKey);

        if (origin is not null)
            request.Headers.Add("Origin", origin);

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();

        return new HttpResult(
            response.StatusCode,
            body,
            response.Headers.WwwAuthenticate.ToString());
    }

    /// <summary>The response may be application/json or an SSE stream (Streamable HTTP).</summary>
    public static string ExtractPayload(string body)
    {
        var trimmed = body.Trim();
        if (trimmed.StartsWith('{'))
            return trimmed;

        foreach (var line in trimmed.Split('\n'))
        {
            var candidate = line.TrimEnd('\r');
            if (!candidate.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var payload = candidate["data:".Length..].Trim();
            if (payload.StartsWith('{'))
                return payload;
        }

        return trimmed;
    }

    public sealed record HttpResult(HttpStatusCode Status, string Body, string WwwAuthenticate);
}
