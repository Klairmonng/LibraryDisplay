using System.Globalization;
using System.Text;

namespace LibraryDisplay.Core.Search;

/// <summary>
/// Culture-invariant text folding for matching: lower-case, Latin diacritics removed (é → e), Cyrillic case-folded.
/// The one place where case folding happens, so it is the same everywhere (search, genres, duplicates).
/// </summary>
public static class TextFolding
{
    /// <summary>Lower-case without combining marks. Bulgarian <c>й</c> is kept (it is a letter, not и + mark).</summary>
    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var decomposed = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        for (var i = 0; i < decomposed.Length; i++)
        {
            var c = decomposed[i];
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                // и/И + combining breve = й/Й: keep it as one Cyrillic letter.
                if (c == '̆' && builder.Length > 0 && builder[^1] == 'и')
                {
                    builder[^1] = 'й';
                }

                continue;
            }

            builder.Append(char.ToLowerInvariant(c) switch
            {
                'ß' => 's',
                'ł' => 'l',
                'ø' => 'o',
                'đ' => 'd',
                var other => other,
            });
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary><see cref="Fold"/>, then every run of non-letters/digits becomes one space ("Sci-Fi!" → "sci fi").</summary>
    public static string FoldWords(string? text)
    {
        var folded = Fold(text);
        var builder = new StringBuilder(folded.Length);
        var pendingSpace = false;
        foreach (var c in folded)
        {
            if (char.IsLetterOrDigit(c))
            {
                if (pendingSpace && builder.Length > 0)
                {
                    builder.Append(' ');
                }

                builder.Append(c);
                pendingSpace = false;
            }
            else
            {
                pendingSpace = true;
            }
        }

        return builder.ToString();
    }
}
