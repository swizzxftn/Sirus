using Sirius.Core.Common;
using Xunit;

namespace Sirius.Tests;

public sealed class ByteFormatterTests
{
    [Theory]
    [InlineData(0, "0 o")]
    [InlineData(512, "512 o")]
    [InlineData(1024, "1.00 Ko")]
    [InlineData(1536, "1.50 Ko")]
    [InlineData(1048576, "1.00 Mo")]
    public void Format_ProducesReadableUnits(long bytes, string expected)
    {
        Assert.Equal(expected, ByteFormatter.Format(bytes));
    }

    [Fact]
    public void Format_HandlesNegativeValues()
    {
        Assert.Equal("—", ByteFormatter.Format(-1));
    }

    [Fact]
    public void FormatSpeed_AddsPerSecondSuffix()
    {
        Assert.Equal("0 o/s", ByteFormatter.FormatSpeed(0));
        Assert.Equal("2.00 Ko/s", ByteFormatter.FormatSpeed(2048));
    }

    [Fact]
    public void FormatEta_HandlesMinutes()
    {
        Assert.Equal("2 min 05 s", ByteFormatter.FormatEta(TimeSpan.FromSeconds(125)));
        Assert.Equal("—", ByteFormatter.FormatEta(null));
    }
}