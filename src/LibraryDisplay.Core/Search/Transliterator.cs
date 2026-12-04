using System.Text;

namespace LibraryDisplay.Core.Search;

/// <summary>
/// Bulgarian → Latin by the Streamlined System (official since 2009): щ = sht, ъ = a, ю = yu, я = ya, ц = ts,
/// final "-ия" = "ia". Search compares both sides in Latin, so "vazov" finds "Вазов" and "под игото" finds "Pod igoto".
/// </summary>
public static class Transliterator
{
    private static readonly Dictionary<char, string> Map = new()
    {
        ['а'] = "a", ['б'] = "b", ['в'] = "v", ['г'] = "g", ['д'] = "d", ['е'] = "e", ['ж'] = "zh", ['з'] = "z",
        ['и'] = "i", ['й'] = "y", ['к'] = "k", ['л'] = "l", ['м'] = "m", ['н'] = "n", ['о'] = "o", ['п'] = "p",
        ['р'] = "r", ['с'] = "s", ['т'] = "t", ['у'] = "u", ['ф'] = "f", ['х'] = "h", ['ц'] = "ts", ['ч'] = "ch",
        ['ш'] = "sh", ['щ'] = "sht", ['ъ'] = "a", ['ь'] = "y", ['ю'] = "yu", ['я'] = "ya",
        // Russian/Ukrainian/Serbian letters that turn up in book data.
        ['ё'] = "yo", ['ы'] = "y", ['э'] = "e", ['є'] = "ye", ['і'] = "i", ['ї'] = "yi", ['ґ'] = "g",
        ['ђ'] = "dj", ['ј'] = "j", ['љ'] = "lj", ['њ'] = "nj", ['ћ'] = "c", ['џ'] = "dz",
    };

    /// <summary>Transliterates lower-case (already folded) text; non-Cyrillic characters pass through.</summary>
    public static string ToLatin(string folded)
    {
        ArgumentNullException.ThrowIfNull(folded);
        var builder = new StringBuilder(folded.Length + 8);
        for (var i = 0; i < folded.Length; i++)
        {
            var c = folded[i];
            if (c == 'я' && i > 0 && folded[i - 1] == 'и' && (i + 1 == folded.Length || !char.IsLetter(folded[i + 1])))
            {
                builder.Append('a'); // "-ия" at the end of a word → "ia" (София → Sofia)
                continue;
            }

            if (Map.TryGetValue(c, out var latin))
            {
                builder.Append(latin);
            }
            else
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    public static bool ContainsCyrillic(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (var c in text)
        {
            if (c is >= 'Ѐ' and <= 'ӿ')
            {
                return true;
            }
        }

        return false;
    }
}
