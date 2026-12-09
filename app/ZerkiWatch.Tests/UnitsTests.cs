using System.Globalization;
using Xunit;
using ZerkiWatch.Core.Formatting;

namespace ZerkiWatch.Tests;

public class UnitsTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    [Fact]
    public void NoTrafficShowsDashes() => Assert.Equal("--", Units.FormatAppRate(0, Inv));

    [Theory]
    [InlineData(48.0, "48.0 Mbps")]
    [InlineData(0.5, "500 kbps")]
    [InlineData(0.00085, "850 bps")]
    [InlineData(0.000008, "8 bps")]
    [InlineData(0.0000001, "1 bps")]
    [InlineData(0.9996, "1.00 Mbps")]
    [InlineData(0.9994, "999 kbps")]
    [InlineData(123.4, "123 Mbps")]
    [InlineData(9.5, "9.50 Mbps")]
    public void UnitFollowsTheSize(double mbps, string expected) => Assert.Equal(expected, Units.FormatAppRate(mbps, Inv));

    [Fact]
    public void FrenchCultureUsesAComma()
    {
        var fr = CultureInfo.GetCultureInfo("fr-FR");
        Assert.Equal("1,50 Mbps", Units.FormatAppRate(1.5, fr));
    }

    [Theory]
    [InlineData(0, "0 Ko")]
    [InlineData(1536, "2 Ko")]
    [InlineData(5 * 1048576.0, "5.0 Mo")]
    [InlineData(1.5 * 1073741824.0, "1.50 Go")]
    [InlineData(2.25 * 1099511627776.0, "2.25 To")]
    public void BytesGetTheUnitOfTheLanguage(double bytes, string expected)
    {
        string Unit(string key) => key switch { "unit.k" => "Ko", "unit.m" => "Mo", "unit.g" => "Go", _ => "To" };
        Assert.Equal(expected, Units.FormatBytes(bytes, Unit, Inv));
    }
}
