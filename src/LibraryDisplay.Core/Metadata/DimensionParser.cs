using System.Globalization;
using System.Text.RegularExpressions;
using LibraryDisplay.Core.Domain;

namespace LibraryDisplay.Core.Metadata;

/// <summary>
/// Parses free-text book sizes into millimetres: Open Library <c>physical_dimensions</c>
/// ("21 x 14 x 2 centimeters", "8 1/2 x 5 1/2 x 1 inches", "24 cm."), Google Books fields ("24.00 cm").
/// </summary>
public static partial class DimensionParser
{
    /// <summary>Plausible book heights; anything outside is treated as a parsing mistake.</summary>
    public const double MinHeightMm = 50;
    public const double MaxHeightMm = 600;

    /// <summary>
    /// "a x b [x c] unit": the larger of the first two numbers is the height, the smaller the width, the third the
    /// thickness. A single number is a height. Unknown unit → centimetres (the common library convention).
    /// </summary>
    public static Dimensions Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return default;
        }

        var factor = UnitFactor(text);
        var numbers = Numbers(text);
        if (numbers.Count == 0)
        {
            return default;
        }

        var mm = numbers.Select(n => n * factor).ToList();
        double height, width;
        double? thickness = mm.Count >= 3 ? mm[2] : null;
        if (mm.Count == 1)
        {
            return InRange(mm[0]) ? new Dimensions(Round(mm[0]), null, null) : default;
        }

        height = Math.Max(mm[0], mm[1]);
        width = Math.Min(mm[0], mm[1]);
        if (!InRange(height))
        {
            return default;
        }

        return new Dimensions(Round(height), Round(width), thickness is { } t && t > 0 && t < height ? Round(t) : null);
    }

    /// <summary>One length such as "24.00 cm", "9.5 inches" or "15 мм"; null if unreadable.</summary>
    public static double? ParseLength(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var numbers = Numbers(text);
        return numbers.Count == 1 && numbers[0] > 0 ? Round(numbers[0] * UnitFactor(text)) : null;
    }

    /// <summary>Page count from Open Library <c>pagination</c> such as "xii, 310 p." (the largest arabic number).</summary>
    public static int? ParsePageCount(string? pagination)
    {
        if (string.IsNullOrWhiteSpace(pagination))
        {
            return null;
        }

        var best = 0;
        foreach (Match match in IntegerRegex().Matches(pagination))
        {
            if (int.TryParse(match.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value > best && value < 20000)
            {
                best = value;
            }
        }

        return best > 0 ? best : null;
    }

    private static double UnitFactor(string text)
    {
        if (MillimetreRegex().IsMatch(text))
        {
            return 1;
        }

        if (InchRegex().IsMatch(text))
        {
            return 25.4;
        }

        return 10; // cm, centimeters, см, or no unit
    }

    private static List<double> Numbers(string text)
    {
        var result = new List<double>();
        foreach (Match match in NumberRegex().Matches(text))
        {
            var whole = Parse(match.Groups["whole"].Value);
            if (match.Groups["num"].Success)
            {
                var den = Parse(match.Groups["den"].Value);
                if (den > 0)
                {
                    whole += Parse(match.Groups["num"].Value) / den;
                }
            }

            result.Add(whole);
        }

        return result;

        static double Parse(string s) =>
            double.Parse(s.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    private static bool InRange(double heightMm) => heightMm is >= MinHeightMm and <= MaxHeightMm;

    private static double Round(double mm) => Math.Round(mm, 1);

    // "8 1/2", "21,5", "13.97"
    [GeneratedRegex(@"(?<whole>\d+(?:[.,]\d+)?)(?:\s+(?<num>\d+)/(?<den>\d+))?", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRegex();

    [GeneratedRegex(@"\d+")]
    private static partial Regex IntegerRegex();

    [GeneratedRegex(@"(\d|\b)(mm|millimet(er|re)s?|мм)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MillimetreRegex();

    [GeneratedRegex(@"(\d|\b)(in\.?|inch(es)?)(\b|$)|\d\s*(""|”|″)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InchRegex();
}
