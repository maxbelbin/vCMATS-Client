using System.Globalization;
using vCMATS.Client.Core.Geo;

namespace vCMATS.Client.Core.Datasets.VatSys;

/// <summary>
/// Reads the latitude/longitude pairs used throughout vatSys profiles. They
/// are ISO 6709 strings with no separator, and three precisions are in use:
/// <list type="bullet">
/// <item><c>-34.945000+138.526389</c> — decimal degrees</item>
/// <item><c>-3242.31+15218.90</c> — degrees and decimal minutes</item>
/// <item><c>-344727.000+1382426.000</c> — degrees, minutes and decimal seconds</item>
/// </list>
/// Which one applies is decided by how many digits come before the decimal point.
/// </summary>
public static class VatSysCoordinate
{
    public static bool TryParse(ReadOnlySpan<char> text, out Coordinate coordinate)
    {
        coordinate = default;
        text = text.Trim();
        if (text.Length < 4 || !IsSign(text[0])) return false;

        var split = -1;
        for (var i = 1; i < text.Length; i++)
        {
            if (IsSign(text[i]))
            {
                split = i;
                break;
            }
        }

        if (split < 0) return false;
        if (!TryParsePart(text[..split], degreeDigits: 2, out var latitude)) return false;
        if (!TryParsePart(text[split..], degreeDigits: 3, out var longitude)) return false;
        if (Math.Abs(latitude) > 90 || Math.Abs(longitude) > 180) return false;

        coordinate = new Coordinate(latitude, longitude);
        return true;
    }

    /// <summary>True when the text is meant to be a coordinate, whether or not it is a valid one.</summary>
    public static bool LooksLikeCoordinate(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        return text.Length > 1 && IsSign(text[0]) && (char.IsAsciiDigit(text[1]) || IsSign(text[1]));
    }

    private static bool IsSign(char c) => c is '+' or '-';

    private static bool TryParsePart(ReadOnlySpan<char> part, int degreeDigits, out double value)
    {
        value = 0;
        var negative = part[0] == '-';
        var body = part[1..];

        var dot = body.IndexOf('.');
        var whole = dot < 0 ? body : body[..dot];
        var fraction = dot < 0 ? default : body[(dot + 1)..];
        if (whole.IsEmpty || !AllDigits(whole) || !AllDigits(fraction)) return false;

        // The digits beyond the degrees are minutes (2 more) or minutes and seconds (4 more).
        var extra = whole.Length - degreeDigits;
        if (extra is not (0 or 2 or 4)) return false;

        // Always parse with the invariant culture: profiles use a full stop as
        // the decimal separator whatever the machine's regional settings are.
        const NumberStyles style = NumberStyles.AllowDecimalPoint;
        var culture = CultureInfo.InvariantCulture;

        switch (extra)
        {
            case 0:
                if (!double.TryParse(body, style, culture, out value)) return false;
                break;

            case 2:
            {
                var degrees = int.Parse(whole[..degreeDigits], culture);
                if (!double.TryParse(body[degreeDigits..], style, culture, out var minutes)) return false;
                value = degrees + minutes / 60;
                break;
            }

            default:
            {
                var degrees = int.Parse(whole[..degreeDigits], culture);
                var minutes = int.Parse(whole.Slice(degreeDigits, 2), culture);
                if (!double.TryParse(body[(degreeDigits + 2)..], style, culture, out var seconds)) return false;
                value = degrees + minutes / 60.0 + seconds / 3600;
                break;
            }
        }

        if (negative) value = -value;
        return true;
    }

    private static bool AllDigits(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (!char.IsAsciiDigit(c)) return false;
        }

        return true;
    }
}
