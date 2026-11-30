using System.Security.Cryptography;
using System.Text;
using System.Threading.RateLimiting;
using McpHosting.Configuration;
using McpHosting.Http.Security;
using Microsoft.AspNetCore.Http;

namespace McpHosting.Http.RateLimiting;

/// <summary>
/// Per-client limiter partitioning: a stable token hash if a token is presented,
/// otherwise the IP address. The token never appears in the key in plain text.
/// </summary>
public static class RateLimitSetup
{
    /// <summary>Creates a partition with a fixed-window limit from the options.</summary>
    public static RateLimitPartition<string> CreatePartition(
        HttpContext context,
        RateLimitOptions options,
        bool acceptApiKeyHeader)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(options);

        return RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: ResolvePartitionKey(context, acceptApiKeyHeader),
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = Math.Max(1, options.PermitLimit),
                Window = TimeSpan.FromSeconds(Math.Max(1, options.WindowSeconds)),
                QueueLimit = Math.Max(0, options.QueueLimit),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                AutoReplenishment = true,
            });
    }

    /// <summary>Partition key: <c>token:&lt;hash&gt;</c> or <c>ip:&lt;address&gt;</c>.</summary>
    public static string ResolvePartitionKey(HttpContext context, bool acceptApiKeyHeader)
    {
        ArgumentNullException.ThrowIfNull(context);

        var token = TokenComparer.Extract(context.Request, acceptApiKeyHeader);
        if (!string.IsNullOrEmpty(token))
            return "token:" + ShortHash(token);

        var address = context.Connection.RemoteIpAddress;
        return address is null ? "unknown" : "ip:" + address;
    }

    private static string ShortHash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))[..16];
}
