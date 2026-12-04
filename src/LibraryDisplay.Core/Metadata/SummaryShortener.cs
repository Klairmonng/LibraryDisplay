using System.Text;

namespace LibraryDisplay.Core.Metadata;

/// <summary>
/// Short summary from an API blurb (spec §4.4): plain text, whole sentences until 3 sentences or 450 characters;
/// a first sentence longer than 450 characters is cut at a word boundary with "…".
/// </summary>
public static class SummaryShortener
{
    public const int MaxSentences = 3;
    public const int MaxLength = 450;
    private const char Ellipsis = '…';

    public static string Shorten(string? blurb)
    {
        var text = HtmlText.ToPlainText(blurb);
        if (text.Length == 0)
        {
            return string.Empty;
        }

        var sentences = SplitSentences(text);
        var result = new StringBuilder();
        var count = 0;
        foreach (var sentence in sentences)
        {
            var addedLength = (result.Length > 0 ? 1 : 0) + sentence.Length;
            if (count == MaxSentences || (count > 0 && result.Length + addedLength > MaxLength))
            {
                break;
            }

            if (count == 0 && sentence.Length > MaxLength)
            {
                return CutAtWord(sentence, MaxLength);
            }

            if (result.Length > 0)
            {
                result.Append(' ');
            }

            result.Append(sentence);
            count++;
        }

        return result.ToString();
    }

    /// <summary>
    /// Splits at <c>. ! ? …</c> (closing quotes/brackets allowed after them) followed by whitespace and an
    /// upper-case letter (Latin or Cyrillic), an opening quote/dash, or the end of the text.
    /// </summary>
    public static IReadOnlyList<string> SplitSentences(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sentences = new List<string>();
        var start = 0;
        var i = 0;
        while (i < text.Length)
        {
            if (!IsTerminator(text[i]))
            {
                i++;
                continue;
            }

            var end = i + 1;
            while (end < text.Length && (IsTerminator(text[end]) || IsCloser(text[end])))
            {
                end++;
            }

            if (end >= text.Length)
            {
                break;
            }

            if (char.IsWhiteSpace(text[end]))
            {
                var next = end;
                while (next < text.Length && char.IsWhiteSpace(text[next]))
                {
                    next++;
                }

                if (next < text.Length && StartsSentence(text[next]) && !IsAbbreviation(text, start, i))
                {
                    sentences.Add(text[start..end].Trim());
                    start = next;
                    i = next;
                    continue;
                }
            }

            i = end;
        }

        var last = text[start..].Trim();
        if (last.Length > 0)
        {
            sentences.Add(last);
        }

        return sentences;
    }

    private static string CutAtWord(string sentence, int max)
    {
        var limit = max - 1; // room for the ellipsis
        var cut = sentence.LastIndexOf(' ', limit);
        if (cut < max / 2)
        {
            cut = limit;
        }

        return sentence[..cut].TrimEnd(' ', ',', ';', ':', '-', '–', '—') + Ellipsis;
    }

    private static bool IsTerminator(char c) => c is '.' or '!' or '?' or '…';

    private static bool IsCloser(char c) => c is '"' or '\'' or '”' or '’' or '»' or ')' or ']';

    private static bool StartsSentence(char c) =>
        char.IsUpper(c) || char.IsDigit(c) || c is '"' or '“' or '„' or '«' or '\'' or '—' or '–' or '(';

    /// <summary>Single capital letters ("J. R. R. Tolkien", "Ив. Вазов") are initials, not sentence ends.</summary>
    private static bool IsAbbreviation(string text, int sentenceStart, int terminatorIndex)
    {
        if (text[terminatorIndex] != '.')
        {
            return false;
        }

        var wordStart = terminatorIndex;
        while (wordStart > sentenceStart && char.IsLetter(text[wordStart - 1]))
        {
            wordStart--;
        }

        var word = text.AsSpan(wordStart, terminatorIndex - wordStart);
        if (word.Length == 1 && char.IsUpper(word[0]))
        {
            return true;
        }

        // Common title/name abbreviations (EN + BG).
        return word.Length <= 4 && (word is "Mr" or "Mrs" or "Ms" or "Dr" or "St" or "Jr" or "Sr" or "vs" or "Ив" or "Хр" or "Св" or "проф" or "д-р" or "гр" or "ул" or "т.е" or "напр");
    }
}
