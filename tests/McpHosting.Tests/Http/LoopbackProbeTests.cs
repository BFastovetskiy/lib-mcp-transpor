using McpHosting.Http.Security;

namespace McpHosting.Tests.Http;

public class LoopbackProbeTests
{
    [Theory]
    [InlineData("http://127.0.0.1:5000")]
    [InlineData("http://localhost:5000")]
    [InlineData("http://LOCALHOST")]
    [InlineData("http://[::1]:5000")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.42")]
    [InlineData("::1")]
    [InlineData("[::1]")]
    [InlineData("localhost")]
    public void IsLoopbackBind_AcceptsLocalAddresses(string value)
    {
        Assert.True(LoopbackProbe.IsLoopbackBind(value));
    }

    [Theory]
    [InlineData("http://0.0.0.0:5000")]
    [InlineData("http://*:5000")]
    [InlineData("http://[::]:5000")]
    [InlineData("http://192.168.1.10:5000")]
    [InlineData("http://example.com:5000")]
    [InlineData("0.0.0.0")]
    [InlineData("::1:5000")]
    [InlineData("*")]
    [InlineData("+")]
    [InlineData("::")]
    [InlineData("example.com")]
    [InlineData("not a host!")]
    [InlineData("")]
    [InlineData(null)]
    public void IsLoopbackBind_RejectsExternalOrUnknownValues(string? value)
    {
        Assert.False(LoopbackProbe.IsLoopbackBind(value));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://localhost:3000")]
    [InlineData("http://127.0.0.1:3000")]
    [InlineData("http://[::1]:3000")]
    public void IsOriginAllowed_AcceptsMissingAndLoopbackOrigins(string? origin)
    {
        Assert.True(LoopbackProbe.IsOriginAllowed(origin));
    }

    [Theory]
    [InlineData("http://evil.example")]
    [InlineData("https://192.168.1.10")]
    [InlineData("null")]
    [InlineData("not a uri")]
    public void IsOriginAllowed_RejectsExternalOrigins(string origin)
    {
        Assert.False(LoopbackProbe.IsOriginAllowed(origin));
    }
}
