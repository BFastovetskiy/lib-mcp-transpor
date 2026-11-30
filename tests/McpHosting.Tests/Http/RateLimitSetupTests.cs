using System.Net;
using McpHosting.Http.RateLimiting;
using Microsoft.AspNetCore.Http;

namespace McpHosting.Tests.Http;

public class RateLimitSetupTests
{
    [Fact]
    public void WithoutToken_PartitionKeyIsRemoteIp()
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("10.1.2.3");

        Assert.Equal("ip:10.1.2.3", RateLimitSetup.ResolvePartitionKey(context, acceptApiKeyHeader: true));
    }

    [Fact]
    public void WithoutTokenAndIp_PartitionKeyIsUnknown()
    {
        var context = new DefaultHttpContext();

        Assert.Equal("unknown", RateLimitSetup.ResolvePartitionKey(context, acceptApiKeyHeader: true));
    }

    [Fact]
    public void BearerToken_ProducesStableHashedKey()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer super-secret";

        var first = RateLimitSetup.ResolvePartitionKey(context, acceptApiKeyHeader: true);
        var second = RateLimitSetup.ResolvePartitionKey(context, acceptApiKeyHeader: true);

        Assert.Equal(first, second);
        Assert.StartsWith("token:", first, StringComparison.Ordinal);
        Assert.DoesNotContain("super-secret", first, StringComparison.Ordinal);
        Assert.Equal(6 + 16, first.Length);
    }

    [Fact]
    public void ApiKeyHeader_TakesPrecedence_WhenEnabled()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer bearer-token";
        context.Request.Headers["X-Api-Key"] = "api-key";

        var withApiKey = RateLimitSetup.ResolvePartitionKey(context, acceptApiKeyHeader: true);
        var withoutApiKey = RateLimitSetup.ResolvePartitionKey(context, acceptApiKeyHeader: false);

        Assert.NotEqual(withApiKey, withoutApiKey);
    }
}
