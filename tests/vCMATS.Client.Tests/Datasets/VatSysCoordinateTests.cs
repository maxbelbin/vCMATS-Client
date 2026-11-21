using System.Globalization;
using vCMATS.Client.Core.Datasets.VatSys;

namespace vCMATS.Client.Tests.Datasets;

public class VatSysCoordinateTests
{
    [Theory]
    // Decimal degrees.
    [InlineData("-34.945000+138.526389", -34.945, 138.526389)]
    [InlineData("-07.0+166.0", -7.0, 166.0)]
    [InlineData("+51.5-000.1", 51.5, -0.1)]
    // Degrees and decimal minutes.
    [InlineData("-3242.31+15218.90", -(32 + 42.31 / 60), 152 + 18.90 / 60)]
    // Degrees, minutes and decimal seconds.
    [InlineData("-344727.000+1382426.000", -(34 + 47 / 60.0 + 27 / 3600.0), 138 + 24 / 60.0 + 26 / 3600.0)]
    [InlineData("-270442.0946+1175658.5059", -(27 + 4 / 60.0 + 42.0946 / 3600), 117 + 56 / 60.0 + 58.5059 / 3600)]
    // No fractional part at all.
    [InlineData("-10+120", -10, 120)]
    [InlineData("-100000+1200000", -10, 120)]
    // Surrounding whitespace, as found inside multi-line elements.
    [InlineData("  -10.5+121.5\r\n", -10.5, 121.5)]
    public void Reads_every_precision_in_use(string text, double latitude, double longitude)
    {
        Assert.True(VatSysCoordinate.TryParse(text, out var coordinate));
        Assert.Equal(latitude, coordinate.Latitude, precision: 9);
        Assert.Equal(longitude, coordinate.Longitude, precision: 9);
    }

    [Theory]
    [InlineData("")]
    [InlineData("MAKKA")]
    [InlineData("CS VOR")]
    [InlineData("VALRA.A339.ELBIS")]
    // Both taken from a published dataset.
    [InlineData("--125412.60+1412815.50")]
    [InlineData("-272251.70+153071+.97")]
    // Wrong number of digits for any precision.
    [InlineData("-345.0+138.0")]
    [InlineData("-34.0+13.0")]
    // Out of range.
    [InlineData("-95.0+138.0")]
    [InlineData("-34.0+190.0")]
    // Missing longitude.
    [InlineData("-34.945000")]
    public void Rejects_anything_else(string text)
    {
        Assert.False(VatSysCoordinate.TryParse(text, out _));
    }

    [Fact]
    public void Ignores_the_regional_settings_of_the_machine()
    {
        // German uses a comma as the decimal separator; the data never does.
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            Assert.True(VatSysCoordinate.TryParse("-34.945000+138.526389", out var coordinate));
            Assert.Equal(-34.945, coordinate.Latitude, precision: 9);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("--125412.60+1412815.50", true)]
    [InlineData("-272251.70+153071+.97", true)]
    [InlineData("MAKKA", false)]
    [InlineData("PEA304015", false)]
    public void Tells_a_damaged_coordinate_from_a_name(string text, bool looksLikeCoordinate)
    {
        Assert.Equal(looksLikeCoordinate, VatSysCoordinate.LooksLikeCoordinate(text));
    }
}
