using System.Globalization;
using System.Xml.Linq;

namespace vCMATS.Client.Core.Datasets.VatSys;

/// <summary>
/// Lenient XML access. Profiles are written by hand and by several tools, so
/// element and attribute names are matched without regard to case or
/// namespace, and values such as <c>True</c>, <c>true</c> and <c>TRUE</c> all work.
/// </summary>
internal static class ProfileXml
{
    public static IEnumerable<XElement> Children(this XElement parent, string name) =>
        parent.Elements().Where(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase));

    public static XElement? Child(this XElement parent, string name) => parent.Children(name).FirstOrDefault();

    /// <summary>The first of the given attributes that is present, trimmed; null when none is.</summary>
    public static string? Attr(this XElement element, params string[] names)
    {
        foreach (var name in names)
        {
            foreach (var attribute in element.Attributes())
            {
                if (attribute.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))
                {
                    var value = attribute.Value.Trim();
                    return value.Length == 0 ? null : value;
                }
            }
        }

        return null;
    }

    public static bool BoolAttr(this XElement element, string name, bool fallback) =>
        bool.TryParse(element.Attr(name), out var value) ? value : fallback;

    public static int? IntAttr(this XElement element, string name) =>
        ParseDouble(element.Attr(name)) is { } value ? (int)Math.Round(value) : null;

    public static double? DoubleAttr(this XElement element, string name) => ParseDouble(element.Attr(name));

    public static TEnum? EnumAttr<TEnum>(this XElement element, string name)
        where TEnum : struct, Enum
    {
        var text = element.Attr(name);
        if (text is null || char.IsAsciiDigit(text[0]) || text[0] == '-') return null;
        return Enum.TryParse<TEnum>(text, ignoreCase: true, out var value) ? value : null;
    }

    public static double? ParseDouble(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>Splits a slash-separated list of points, dropping blanks and surrounding whitespace.</summary>
    public static IEnumerable<string> PointTokens(string? text) => Split(text, '/');

    /// <summary>Splits a comma-separated list of names.</summary>
    public static List<string> NameList(string? text) => Split(text, ',').ToList();

    private static IEnumerable<string> Split(string? text, char separator) =>
        string.IsNullOrWhiteSpace(text)
            ? []
            : text.Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
