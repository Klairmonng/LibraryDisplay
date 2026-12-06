namespace LibraryDisplay.Core.Search;

/// <summary>Text in two comparable forms: folded words, and the same transliterated to Latin.</summary>
internal readonly struct SearchableText
{
    private readonly string _folded;
    private readonly string _latin;

    public SearchableText(string? text)
    {
        _folded = TextFolding.FoldWords(text);
        _latin = Transliterator.ToLatin(_folded);
    }

    public bool IsEmpty => _folded.Length == 0;

    public bool StartsWith(SearchableText q) =>
        _folded.StartsWith(q._folded, StringComparison.Ordinal) || _latin.StartsWith(q._latin, StringComparison.Ordinal);

    public bool WordStartsWith(SearchableText q) =>
        (" " + _folded).Contains(" " + q._folded, StringComparison.Ordinal) ||
        (" " + _latin).Contains(" " + q._latin, StringComparison.Ordinal);

    public bool Contains(SearchableText q) =>
        _folded.Contains(q._folded, StringComparison.Ordinal) || _latin.Contains(q._latin, StringComparison.Ordinal);
}
