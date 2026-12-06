using System.Text;

namespace LibraryDisplay.Core.Metadata;

/// <summary>A validated ISBN. <see cref="Isbn10"/> exists only for 978-prefixed ISBN-13s.</summary>
public sealed record Isbn(string Isbn13, string? Isbn10);

/// <summary>ISBN-10/13 detection and checksum validation (spec §4.1: hyphens/spaces ignored).</summary>
public static class IsbnParser
{
    /// <summary>
    /// Parses text such as "978-954-09-0506-9", "ISBN 954-09-0506-4" or "isbn-13: 9789540905069".
    /// Returns false for anything that is not exactly one valid ISBN.
    /// </summary>
    public static bool TryParse(string? text, out Isbn isbn)
    {
        isbn = null!;
        var compact = Compact(text);
        if (compact is null)
        {
            return false;
        }

        if (compact.Length == 13 && IsValidIsbn13(compact))
        {
            isbn = new Isbn(compact, ToIsbn10(compact));
            return true;
        }

        if (compact.Length == 10 && IsValidIsbn10(compact))
        {
            isbn = new Isbn(ToIsbn13(compact), compact);
            return true;
        }

        return false;
    }

    public static bool IsValidIsbn13(string digits)
    {
        if (digits is not { Length: 13 } || !digits.All(char.IsAsciiDigit) || !(digits.StartsWith("978", StringComparison.Ordinal) || digits.StartsWith("979", StringComparison.Ordinal)))
        {
            return false;
        }

        return digits[12] - '0' == Isbn13CheckDigit(digits.AsSpan(0, 12));
    }

    public static bool IsValidIsbn10(string text)
    {
        if (text is not { Length: 10 } || text.AsSpan(0, 9).ContainsAnyExceptInRange('0', '9'))
        {
            return false;
        }

        var check = Isbn10CheckChar(text.AsSpan(0, 9));
        return char.ToUpperInvariant(text[9]) == check;
    }

    public static string ToIsbn13(string isbn10)
    {
        var body = "978" + isbn10[..9];
        return body + (char)('0' + Isbn13CheckDigit(body));
    }

    /// <summary>ISBN-10 for a 978 ISBN-13, otherwise null (979 has no ISBN-10).</summary>
    public static string? ToIsbn10(string isbn13)
    {
        if (!isbn13.StartsWith("978", StringComparison.Ordinal))
        {
            return null;
        }

        var body = isbn13.Substring(3, 9);
        return body + Isbn10CheckChar(body);
    }

    private static string? Compact(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var span = text.AsSpan().Trim();
        if (span.StartsWith("isbn", StringComparison.OrdinalIgnoreCase))
        {
            span = span[4..];
            if (span.StartsWith("-13", StringComparison.Ordinal) || span.StartsWith("-10", StringComparison.Ordinal))
            {
                span = span[3..];
            }
            else if (span.StartsWith("13", StringComparison.Ordinal) || span.StartsWith("10", StringComparison.Ordinal))
            {
                // "ISBN13: …" — only strip when followed by a separator, not when it is the start of the number.
                if (span.Length > 2 && (span[2] == ':' || char.IsWhiteSpace(span[2])))
                {
                    span = span[2..];
                }
            }

            span = span.TrimStart(" :".AsSpan());
        }

        var builder = new StringBuilder(13);
        foreach (var c in span)
        {
            if (char.IsAsciiDigit(c) || c is 'X' or 'x')
            {
                builder.Append(char.ToUpperInvariant(c));
            }
            else if (c is not ('-' or ' ' or '‐' or '‑' or '–'))
            {
                return null;
            }
        }

        return builder.Length is 10 or 13 ? builder.ToString() : null;
    }

    private static int Isbn13CheckDigit(ReadOnlySpan<char> first12)
    {
        var sum = 0;
        for (var i = 0; i < 12; i++)
        {
            sum += (first12[i] - '0') * (i % 2 == 0 ? 1 : 3);
        }

        return (10 - (sum % 10)) % 10;
    }

    private static char Isbn10CheckChar(ReadOnlySpan<char> first9)
    {
        var sum = 0;
        for (var i = 0; i < 9; i++)
        {
            sum += (first9[i] - '0') * (10 - i);
        }

        var check = (11 - (sum % 11)) % 11;
        return check == 10 ? 'X' : (char)('0' + check);
    }
}
