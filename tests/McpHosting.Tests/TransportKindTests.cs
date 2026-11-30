using System.ComponentModel;
using McpHosting;

namespace McpHosting.Tests;

public class TransportKindTests
{
    [Theory]
    [InlineData("stdio", TransportKind.Stdio)]
    [InlineData("STDIO", TransportKind.Stdio)]
    [InlineData(" http ", TransportKind.Http)]
    [InlineData("streamable-http", TransportKind.Http)]
    [InlineData("http-stream", TransportKind.Http)]
    [InlineData("Http", TransportKind.Http)]
    public void TryParse_AcceptsCanonicalNamesAndAliases(string value, TransportKind expected)
    {
        Assert.True(TransportNames.TryParse(value, out var transport));
        Assert.Equal(expected, transport);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("carrier-pigeon")]
    [InlineData("sse")]
    public void TryParse_RejectsUnknownValues(string? value)
    {
        Assert.False(TransportNames.TryParse(value, out var transport));
        Assert.Equal(TransportKind.Stdio, transport);
    }

    [Theory]
    [InlineData(TransportKind.Stdio, "stdio")]
    [InlineData(TransportKind.Http, "http")]
    public void ToCliName_ReturnsCanonicalName(TransportKind transport, string expected)
    {
        Assert.Equal(expected, TransportNames.ToCliName(transport));
    }

    [Theory]
    [InlineData("stdio", TransportKind.Stdio)]
    [InlineData("streamable-http", TransportKind.Http)]
    public void TypeConverter_ConvertsFromString(string value, TransportKind expected)
    {
        var converter = TypeDescriptor.GetConverter(typeof(TransportKind));

        Assert.Equal(expected, converter.ConvertFromInvariantString(value));
    }

    [Fact]
    public void TypeConverter_ConvertsToString()
    {
        var converter = TypeDescriptor.GetConverter(typeof(TransportKind));

        Assert.Equal("http", converter.ConvertToInvariantString(TransportKind.Http));
        Assert.Equal("stdio", converter.ConvertToInvariantString(TransportKind.Stdio));
    }

    [Fact]
    public void TypeConverter_ThrowsReadableErrorForUnknownValue()
    {
        var converter = TypeDescriptor.GetConverter(typeof(TransportKind));

        var exception = Assert.Throws<FormatException>(() => converter.ConvertFromInvariantString("grpc"));
        Assert.Contains("grpc", exception.Message, StringComparison.Ordinal);
    }
}
