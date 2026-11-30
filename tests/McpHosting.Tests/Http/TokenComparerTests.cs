using McpHosting.Http.Security;
using Microsoft.AspNetCore.Http;

namespace McpHosting.Tests.Http;

public class TokenComparerTests
{
    [Fact]
    public void FixedTimeEquals_AcceptsExactToken()
    {
        Assert.True(TokenComparer.FixedTimeEquals("secret", "secret"));
    }

    [Theory]
    [InlineData("Secret")]
    [InlineData("secre")]
    [InlineData("secret ")]
    [InlineData("secret2")]
    [InlineData("")]
    [InlineData(null)]
    public void FixedTimeEquals_RejectsDifferentToken(string? provided)
    {
        Assert.False(TokenComparer.FixedTimeEquals(provided, "secret"));
    }

    [Fact]
    public void FixedTimeEquals_HandlesDifferentLengthsWithoutException()
    {
        Assert.False(TokenComparer.FixedTimeEquals(new string('a', 10_000), "short"));
    }

    [Fact]
    public void FixedTimeEquals_RejectsNullExpected()
    {
        Assert.Throws<ArgumentNullException>(() => TokenComparer.FixedTimeEquals("value", null!));
    }

    [Theory]
    [InlineData("Bearer secret", "secret")]
    [InlineData("bearer   secret  ", "secret")]
    [InlineData("BEARER secret", "secret")]
    [InlineData("Basic secret", null)]
    [InlineData("Bearer ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ExtractBearer_ParsesAuthorizationHeader(string? header, string? expected)
    {
        Assert.Equal(expected, TokenComparer.ExtractBearer(header));
    }

    [Fact]
    public void Extract_PrefersApiKeyHeader_WhenEnabled()
    {
        var context = new DefaultHttpContext();
        context.Request.Headers.Authorization = "Bearer bearer-token";
        context.Request.Headers["X-Api-Key"] = "api-key";

        Assert.Equal("api-key", TokenComparer.Extract(context.Request, acceptApiKeyHeader: true));
        Assert.Equal("bearer-token", TokenComparer.Extract(context.Request, acceptApiKeyHeader: false));
    }

    [Fact]
    public void Extract_ReturnsNull_WhenNoCredentials()
    {
        var context = new DefaultHttpContext();

        Assert.Null(TokenComparer.Extract(context.Request, acceptApiKeyHeader: true));
    }
}
